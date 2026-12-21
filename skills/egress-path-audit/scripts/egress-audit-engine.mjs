#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { writeEgressHtml } from './html-reporter.mjs';
import { writeXlsxWorkbook, fCell, nCell } from './xlsx-writer.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const DEFAULT_RULES = path.resolve(__dirname, '..', 'rules', 'tw-egress-office-commercial.preset.json');

export function buildOccupancyGrid(floor) {
  let minX = Infinity, minY = Infinity, maxX = -Infinity, maxY = -Infinity;
  const exp = (p) => { if (!p) return; minX = Math.min(minX, p[0]); minY = Math.min(minY, p[1]); maxX = Math.max(maxX, p[0]); maxY = Math.max(maxY, p[1]); };
  for (const w of (floor.walls || [])) { exp(w.startMm); exp(w.endMm); }
  for (const r of (floor.rooms || [])) { exp(r.centroidMm); for (const bp of (r.boundaryPointsMm || [])) exp(bp); }
  for (const ex of (floor.exits || [])) exp(ex.pointMm);
  if (!Number.isFinite(minX)) { minX = -5000; minY = -5000; maxX = 5000; maxY = 5000; }
  minX -= 2000; minY -= 2000; maxX += 2000; maxY += 2000;
  let cellMm = Math.max(maxX - minX, maxY - minY) > 100000 ? 500 : 250;
  const cols = Math.max(10, Math.min(600, Math.ceil((maxX - minX) / cellMm)));
  const rows = Math.max(10, Math.min(600, Math.ceil((maxY - minY) / cellMm)));
  const blocked = new Uint8Array(cols * rows);
  const toC = (x) => Math.max(0, Math.min(cols - 1, Math.floor((x - minX) / cellMm)));
  const toR = (y) => Math.max(0, Math.min(rows - 1, Math.floor((y - minY) / cellMm)));
  const isBlk = (c, r) => c < 0 || c >= cols || r < 0 || r >= rows || blocked[r * cols + c] === 1;

  for (const w of (floor.walls || [])) {
    const dx = w.endMm[0] - w.startMm[0], dy = w.endMm[1] - w.startMm[1], len = Math.hypot(dx, dy);
    const steps = Math.max(1, Math.ceil(len / (cellMm * 0.35)));
    for (let s = 0; s <= steps; s++) {
      const t = s / steps;
      blocked[toR(w.startMm[1] + dy * t) * cols + toC(w.startMm[0] + dx * t)] = 1;
    }
  }
  for (const d of (floor.doors || [])) {
    const rad = Math.max((d.widthCm * 10) / 2 + 120, cellMm * 1.35);
    const rc = Math.ceil(rad / cellMm), cc = toC(d.centerMm[0]), cr = toR(d.centerMm[1]);
    for (let dy = -rc; dy <= rc; dy++) for (let dx = -rc; dx <= rc; dx++) {
      const c = cc + dx, r = cr + dy;
      if (c >= 0 && c < cols && r >= 0 && r < rows) {
        const px = minX + (c + 0.5) * cellMm, py = minY + (r + 0.5) * cellMm;
        if (Math.hypot(px - d.centerMm[0], py - d.centerMm[1]) <= rad) blocked[r * cols + c] = 0;
      }
    }
  }
  return { minX, minY, cellMm, cols, rows, blocked, toC, toR, isBlk, center: (c, r) => [minX + (c + 0.5) * cellMm, minY + (r + 0.5) * cellMm] };
}

export function findShortestPathAStar(grid, startMm, goalMm) {
  const sc = grid.toC(startMm[0]), sr = grid.toR(startMm[1]);
  const gc = grid.toC(goalMm[0]), gr = grid.toR(goalMm[1]);
  if (grid.isBlk(sc, sr) || grid.isBlk(gc, gr)) return { reachable: false, distanceM: 0, waypointsMm: [] };

  const total = grid.cols * grid.rows, start = sr * grid.cols + sc, goal = gr * grid.cols + gc;
  const gScore = new Float64Array(total).fill(Infinity), came = new Int32Array(total).fill(-1), closed = new Uint8Array(total);
  const h = (c, r) => (Math.max(Math.abs(c - gc), Math.abs(r - gr)) + 0.41421356 * Math.min(Math.abs(c - gc), Math.abs(r - gr))) * grid.cellMm;
  gScore[start] = 0;
  const heap = [[start, h(sc, sr)]];
  const push = (n, p) => { heap.push([n, p]); let i = heap.length - 1; while (i > 0) { const pr = (i - 1) >> 1; if (heap[pr][1] <= heap[i][1]) break; [heap[pr], heap[i]] = [heap[i], heap[pr]]; i = pr; } };
  const pop = () => { const top = heap[0][0], last = heap.pop(); if (heap.length) { heap[0] = last; let i = 0; while (true) { const l = (i << 1) + 1; if (l >= heap.length) break; const r = l + 1, b = (r < heap.length && heap[r][1] < heap[l][1]) ? r : l; if (heap[i][1] <= heap[b][1]) break; [heap[i], heap[b]] = [heap[b], heap[i]]; i = b; } } return top; };

  const dc = [1, -1, 0, 0, 1, 1, -1, -1], dr = [0, 0, 1, -1, 1, -1, 1, -1];
  const cost = [1, 1, 1, 1, 1.41421356, 1.41421356, 1.41421356, 1.41421356].map(k => k * grid.cellMm);
  let found = false;
  while (heap.length) {
    const cur = pop();
    if (cur === goal) { found = true; break; }
    if (closed[cur]) continue;
    closed[cur] = 1;
    const c = cur % grid.cols, r = Math.floor(cur / grid.cols);
    for (let k = 0; k < 8; k++) {
      const nc = c + dc[k], nr = r + dr[k];
      if (grid.isBlk(nc, nr)) continue;
      if (k >= 4 && (grid.isBlk(c + dc[k], r) || grid.isBlk(c, r + dr[k]))) continue;
      const ni = nr * grid.cols + nc;
      if (closed[ni]) continue;
      const tg = gScore[cur] + cost[k];
      if (tg < gScore[ni]) { came[ni] = cur; gScore[ni] = tg; push(ni, tg + h(nc, nr)); }
    }
  }
  if (!found) return { reachable: false, distanceM: 0, waypointsMm: [] };
  const pts = []; let tr = goal;
  while (tr !== -1) { pts.push(grid.center(tr % grid.cols, Math.floor(tr / grid.cols))); tr = came[tr]; }
  pts.reverse();
  pts[0] = startMm; pts[pts.length - 1] = goalMm;
  let mm = 0; for (let i = 0; i < pts.length - 1; i++) mm += Math.hypot(pts[i + 1][0] - pts[i][0], pts[i + 1][1] - pts[i][1]);
  return { reachable: true, distanceM: Math.round(mm / 10) / 100, waypointsMm: pts };
}

export function evaluateEgressSnapshot(snap, rules) {
  const lim = rules.limits || {};
  const issues = [], roomPaths = [], floorSummaries = [], doorChecks = [];
  const add = (code, group, severity, codeArticle, level, targetName, measuredValue, limitValue, message, suggestion, spaceLocation = '', elementName = '') =>
    issues.push({ code, group, severity, codeArticle, level, targetName, spaceLocation: spaceLocation || level || '全棟 / 專案模型', elementName: elementName || targetName || '', measuredValue, limitValue, message, suggestion });

  for (const fl of (snap.floors || [])) {
    const lvl = fl.levelName || '1F';
    const grid = buildOccupancyGrid(fl);
    const exits = fl.exits || [];
    const hab = (fl.rooms || []).filter(r => r.isHabitable);
    for (const d of (fl.doors || []).filter(x => x.isExitDoor)) {
      const dSpace = [d.fromRoomName, d.toRoomName].filter(Boolean).length ? `${lvl} ${[d.fromRoomName, d.toRoomName].filter(Boolean).join(' ↔ ')}` : `${lvl}（門周邊）`;
      let swingOk = true;
      if (d.escapeVectorUnitXY && d.facingUnitXY) {
        const dot = d.facingUnitXY[0] * d.escapeVectorUnitXY[0] + d.facingUnitXY[1] * d.escapeVectorUnitXY[1];
        if (dot < -0.15) {
          swingOk = false;
          add('EG-04-DOOR-SWING-WRONG', 'EG-04', 'BLOCKER', '建技規 §97', lvl, d.name, '逆向開啟', '朝避難方向', `門「${d.name}」疑逆向開啟。`, '翻轉門向。', dSpace, `門 ${d.name}`);
        }
      }
      if (d.widthCm < lim.minExitDoorWidthCm) add('EG-04-DOOR-WIDTH-SMALL', 'EG-04', 'WARNING', '建技規 §90', lvl, d.name, `${d.widthCm}cm`, `>= ${lim.minExitDoorWidthCm}cm`, '出口門寬不足。', '加寬門扇。', dSpace, `門 ${d.name}`);
      doorChecks.push({ levelName: lvl, spaceLocation: dSpace, doorLabel: d.name, widthCm: d.widthCm, swingDirectionOk: swingOk, status: swingOk ? 'PASS' : 'BLOCKER' });
    }

    const limitM = /(?:B\d+|地下)/i.test(lvl) || fl.isWindowless ? lim.windowlessOrBasementLimitM : lim.maxWalkingDistanceM;
    let floorMax = 0;
    for (const rm of hab) {
      let best = null;
      const cands = [rm.centroidMm, ...(rm.boundaryPointsMm || []).map(bp => [bp[0] + (rm.centroidMm[0] - bp[0]) * 0.1, bp[1] + (rm.centroidMm[1] - bp[1]) * 0.1])];
      let worstStart = rm.centroidMm, worstDist = -1;
      for (const st of cands) {
        let minEx = Infinity;
        for (const ex of exits) {
          const rq = findShortestPathAStar(grid, st, ex.pointMm);
          if (rq.reachable && rq.distanceM < minEx) { minEx = rq.distanceM; }
        }
        if (Number.isFinite(minEx) && minEx > worstDist) { worstDist = minEx; worstStart = st; }
      }
      for (const ex of exits) {
        const rq = findShortestPathAStar(grid, worstStart, ex.pointMm);
        if (rq.reachable && (!best || rq.distanceM < best.rq.distanceM)) best = { ex, rq };
      }
      const dA = best ? best.rq.distanceM : 0;
      if (dA > floorMax) floorMax = dA;
      const st = !best ? 'BLOCKER' : (dA > limitM ? 'BLOCKER' : 'PASS');
      if (!best) add('EG-01-ROOM-UNREACHABLE', 'EG-01', 'BLOCKER', '動線連通', lvl, rm.name, '無法到達出口', '可通行', '居室無法連通出口。', '檢查開門。', `${lvl} ${rm.name}`, `房間「${rm.name}」`);
      else if (dA > limitM) add('EG-02-WALKING-EXCEEDED', 'EG-02', 'BLOCKER', '建技規 §93', lvl, rm.name, `${dA}m`, `<= ${limitM}m`, `居室步距 ${dA}m 超限。`, '增設直通梯。', `${lvl} ${rm.name}`, `房間「${rm.name}」→ 出口「${best.ex.name}」`);
      roomPaths.push({ levelName: lvl, roomLabel: rm.name, nearestExitName: best ? best.ex.name : '-', distanceAM: dA, limitM, commonPathM: 0, commonLimitM: limitM * 0.5, status: st });
    }
    floorSummaries.push({ levelName: lvl, habitableRoomCount: hab.length, exitCount: exits.length, maxWalkingDistM: floorMax, limitM, status: floorMax > limitM ? 'BLOCKER' : 'PASS' });
  }

  return {
    meta: { documentTitle: snap.documentTitle || 'Snapshot', profileName: rules.profileName || '', generatedAt: new Date().toISOString() },
    summary: {
      floorCount: floorSummaries.length, roomPathCount: roomPaths.length,
      worstWalkingDistM: roomPaths.reduce((m, x) => Math.max(m, x.distanceAM), 0),
      worstCommonPathM: 0,
      blockerCount: issues.filter(i => i.severity === 'BLOCKER').length,
      warningCount: issues.filter(i => i.severity === 'WARNING').length,
      infoCount: issues.filter(i => i.severity === 'INFO').length
    },
    issues, roomPaths, floorSummaries, doorChecks
  };
}

export function exportEgressReports(res, outDir) {
  const htmlPath = path.join(outDir, 'egress-qa-report.html');
  const xlsxPath = path.join(outDir, 'egress-qa-signoff.xlsx');
  writeEgressHtml(res, htmlPath);
  const paths = res.roomPaths || [];
  writeXlsxWorkbook(xlsxPath, [
    {
      name: '01_避難總覽摘要', enableAutoFilter: false,
      columns: [{ header: '指標', width: 24 }, { header: '數值', width: 20 }],
      rows: [['專案', res.meta.documentTitle], ['最不利步距(m)', paths.length ? fCell(`MAX('02_各居室步距清冊'!D2:D${paths.length + 1})`, res.summary.worstWalkingDistM, 6) : 0]]
    },
    {
      name: '02_各居室步距清冊',
      columns: [{ header: '樓層', width: 10 }, { header: '居室', width: 20 }, { header: '最近出口', width: 16 }, { header: '步距(m)', width: 12 }, { header: '上限(m)', width: 12 }, { header: '使用率', width: 12 }],
      rows: paths.map((r, i) => [r.levelName, r.roomLabel, r.nearestExitName, nCell(r.distanceAM, 6), nCell(r.limitM, 6), fCell(`IF(E${i + 2}>0,D${i + 2}/E${i + 2},0)`, r.distanceAM / r.limitM, 7)])
    },
    {
      name: '03_待修正簽核清單',
      columns: [{ header: '規則碼', width: 22 }, { header: '等級', width: 10 }, { header: '樓層', width: 10 }, { header: '所在空間', width: 24 }, { header: '元件名稱', width: 24 }, { header: '說明', width: 40 }],
      rows: (res.issues || []).map(i => [i.code, i.severity, i.level, i.spaceLocation, i.elementName, i.message])
    }
  ]);
  return { htmlPath, xlsxPath };
}
