#!/usr/bin/env node
import assert from 'node:assert/strict';
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import zlib from 'node:zlib';
import { fileURLToPath } from 'node:url';
import { evaluateEgressSnapshot, exportEgressReports } from './egress-audit-engine.mjs';
import { validateEgressRules } from './validate-rules.mjs';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const rules = JSON.parse(fs.readFileSync(path.resolve(__dirname, '..', 'rules', 'tw-egress-office-commercial.preset.json'), 'utf8'));
assert.equal(validateEgressRules(rules).length, 0);

const snap = {
  documentTitle: 'NodeEgress<script>bad</script>',
  floors: [{
    levelName: '5F',
    walls: [
      { startMm: [0, 0], endMm: [55000, 0] },
      { startMm: [55000, 0], endMm: [55000, 16000] },
      { startMm: [55000, 16000], endMm: [0, 16000] },
      { startMm: [0, 16000], endMm: [0, 0] },
      { startMm: [30000, 0], endMm: [30000, 16000] }
    ],
    doors: [
      { name: '房門', centerMm: [30000, 3000], widthCm: 100, isExitDoor: false },
      { name: '安全梯門', centerMm: [2000, 13000], widthCm: 85, isExitDoor: true, facingUnitXY: [1, 0], escapeVectorUnitXY: [-1, 0] }
    ],
    rooms: [{
      name: '深處會議室', areaSqm: 220, centroidMm: [45000, 8000],
      boundaryPointsMm: [[30000, 0], [55000, 0], [55000, 16000], [30000, 16000]],
      isHabitable: true
    }],
    exits: [{ name: '安全梯A', pointMm: [2000, 13000], widthCm: 85 }]
  }]
};

const res = evaluateEgressSnapshot(snap, rules);
const codes = new Set(res.issues.map(i => i.code));
assert.ok(codes.has('EG-02-WALKING-EXCEEDED'), 'Must detect >50m walking detour');
assert.ok(codes.has('EG-04-DOOR-SWING-WRONG'), 'Must detect wrong door swing');
assert.ok(res.issues.every(i => i.spaceLocation && i.elementName), 'All egress issues have spaceLocation & elementName');

const tmp = fs.mkdtempSync(path.join(os.tmpdir(), 'egress-node-'));
try {
  const { htmlPath, xlsxPath } = exportEgressReports(res, tmp);
  const html = fs.readFileSync(htmlPath, 'utf8');
  assert.ok(!html.includes('<script>bad</script>'));
  assert.ok(!/https?:\/\//i.test(html));
  const buf = fs.readFileSync(xlsxPath);
  let off = 0, s1 = '';
  while (off + 30 <= buf.length && buf.readUInt32LE(off) === 0x04034b50) {
    const cl = buf.readUInt32LE(off + 18), nl = buf.readUInt16LE(off + 26), el = buf.readUInt16LE(off + 28);
    const nm = buf.slice(off + 30, off + 30 + nl).toString('utf8');
    const dt = zlib.inflateRawSync(buf.slice(off + 30 + nl + el, off + 30 + nl + el + cl)).toString('utf8');
    if (nm === 'xl/worksheets/sheet1.xml') s1 = dt;
    off += 30 + nl + el + cl;
  }
  assert.ok(s1.includes("<f>MAX('02_各居室步距清冊'!D2:D"));
  console.log('ALL NODEJS EGRESS-PATH-QA ASSERTIONS PASSED.');
} finally {
  fs.rmSync(tmp, { recursive: true, force: true });
}
