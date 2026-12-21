import fs from 'node:fs';
import path from 'node:path';

const esc = (s) => String(s ?? '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&#39;');

export function renderEgressHtml(res) {
  const m = res.meta || {}, s = res.summary || {};
  const embedded = JSON.stringify(res).replace(/<\//g, '<\\/');
  return `<!DOCTYPE html><html lang="zh-Hant"><head><meta charset="UTF-8"><title>逃生步距 QA — ${esc(m.documentTitle)}</title><style>body{font-family:"Microsoft JhengHei",sans-serif;background:#f8fafc;color:#0f172a;margin:20px}table{width:100%;border-collapse:collapse;background:#fff}th,td{border:1px solid #e2e8f0;padding:8px;font-size:13px;text-align:left}th{background:#f1f5f9}</style></head><body><h1>逃生動線與步行距離 QA（${esc(m.documentTitle)}）</h1><p>最不利步距：${Number(s.worstWalkingDistM || 0).toFixed(2)} m ｜ 最大重複步距：${Number(s.worstCommonPathM || 0).toFixed(2)} m ｜ BLOCKER=${s.blockerCount || 0} / WARNING=${s.warningCount || 0}</p><table><thead><tr><th>規則碼</th><th>等級</th><th>樓層</th><th>所在空間</th><th>元件名稱</th><th>說明</th></tr></thead><tbody id="tb"></tbody></table><script id="d" type="application/json">${embedded}</script><script>const esc=v=>String(v??'').replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/"/g,'&quot;');const D=JSON.parse(document.getElementById('d').textContent);document.getElementById('tb').innerHTML=(D.issues||[]).map(i=>'<tr><td>'+esc(i.code)+'</td><td>'+esc(i.severity)+'</td><td>'+esc(i.level)+'</td><td>'+esc(i.spaceLocation)+'</td><td>'+esc(i.elementName)+'</td><td>'+esc(i.message)+'</td></tr>').join('');</script></body></html>`;
}

export function writeEgressHtml(res, filePath) {
  fs.mkdirSync(path.dirname(path.resolve(filePath)), { recursive: true });
  fs.writeFileSync(filePath, renderEgressHtml(res), 'utf8');
}
