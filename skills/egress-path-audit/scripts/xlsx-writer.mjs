import fs from 'node:fs';
import path from 'node:path';
import zlib from 'node:zlib';

const CRC_TABLE = new Uint32Array(256);
for (let i = 0; i < 256; i++) {
  let c = i;
  for (let k = 0; k < 8; k++) c = (c & 1) ? (0xedb88320 ^ (c >>> 1)) : (c >>> 1);
  CRC_TABLE[i] = c >>> 0;
}
function crc32(buf) {
  let crc = 0xffffffff;
  for (let i = 0; i < buf.length; i++) crc = CRC_TABLE[(crc ^ buf[i]) & 0xff] ^ (crc >>> 8);
  return (crc ^ 0xffffffff) >>> 0;
}
export function sanitizeXmlText(val) {
  if (val === null || val === undefined) return '';
  return String(val).replace(/[\x00-\x08\x0B\x0C\x0E-\x1F\r]/g, '').replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;').replace(/'/g, '&apos;');
}
function sanitizeSheetName(name, used) {
  let c = String(name || 'Sheet').replace(/[:\\/?*\[\]\x00-\x1F]/g, '_').trim().slice(0, 31) || 'Sheet';
  let cand = c, idx = 1;
  while (used.has(cand)) { const s = `_${idx++}`; cand = c.slice(0, 31 - s.length) + s; }
  used.add(cand); return cand;
}
function colLetter(n0) {
  let n = n0 + 1, s = '';
  while (n > 0) { const r = (n - 1) % 26; s = String.fromCharCode(65 + r) + s; n = Math.floor((n - 1) / 26); }
  return s;
}
function buildZip(entries) {
  const d = new Date();
  const dosT = ((d.getHours() & 0x1f) << 11) | ((d.getMinutes() & 0x3f) << 5) | ((d.getSeconds() >> 1) & 0x1f);
  const dosD = (((Math.max(1980, d.getFullYear()) - 1980) & 0x7f) << 9) | (((d.getMonth() + 1) & 0x0f) << 5) | (d.getDate() & 0x1f);
  const lc = [], cc = []; let off = 0;
  for (const e of entries) {
    const nb = Buffer.from(e.name, 'utf8'), rb = Buffer.from(String(e.data), 'utf8'), cb = zlib.deflateRawSync(rb), crc = crc32(rb);
    const lfh = Buffer.alloc(30);
    lfh.writeUInt32LE(0x04034b50, 0); lfh.writeUInt16LE(20, 4); lfh.writeUInt16LE(0x0800, 6); lfh.writeUInt16LE(8, 8);
    lfh.writeUInt16LE(dosT, 10); lfh.writeUInt16LE(dosD, 12); lfh.writeUInt32LE(crc, 14); lfh.writeUInt32LE(cb.length, 18);
    lfh.writeUInt32LE(rb.length, 22); lfh.writeUInt16LE(nb.length, 26); lfh.writeUInt16LE(0, 28);
    lc.push(lfh, nb, cb);
    const cdh = Buffer.alloc(46);
    cdh.writeUInt32LE(0x02014b50, 0); cdh.writeUInt16LE(20, 4); cdh.writeUInt16LE(20, 6); cdh.writeUInt16LE(0x0800, 8);
    cdh.writeUInt16LE(8, 10); cdh.writeUInt16LE(dosT, 12); cdh.writeUInt16LE(dosD, 14); cdh.writeUInt32LE(crc, 16);
    cdh.writeUInt32LE(cb.length, 20); cdh.writeUInt32LE(rb.length, 24); cdh.writeUInt16LE(nb.length, 28); cdh.writeUInt32LE(off, 42);
    cc.push(cdh, nb); off += lfh.length + nb.length + cb.length;
  }
  const cdb = Buffer.concat(cc), eocd = Buffer.alloc(22);
  eocd.writeUInt32LE(0x06054b50, 0); eocd.writeUInt16LE(entries.length, 8); eocd.writeUInt16LE(entries.length, 10);
  eocd.writeUInt32LE(cdb.length, 12); eocd.writeUInt32LE(off, 16);
  return Buffer.concat([...lc, cdb, eocd]);
}
export const fCell = (formula, cachedValue, styleIndex = 6) => ({ __kind: 'formula', formula, cachedValue, styleIndex });
export const nCell = (value, styleIndex = 6) => ({ __kind: 'num', value, styleIndex });

export function writeXlsxWorkbook(filePath, sheets) {
  const used = new Set();
  for (const sh of sheets) sh.safeName = sanitizeSheetName(sh.name, used);
  const sst = [], smap = new Map();
  const intern = (s) => { const c = sanitizeXmlText(s); if (smap.has(c)) return smap.get(c); const id = sst.length; sst.push(c); smap.set(c, id); return id; };
  const sfiles = sheets.map((sh, sIdx) => {
    const cols = sh.columns || [], rows = sh.rows || [], lc = colLetter(Math.max(cols.length, 1) - 1);
    const colsXml = cols.length ? `<cols>${cols.map((c, i) => `<col min="${i + 1}" max="${i + 1}" width="${c.width || 18}" customWidth="1"/>`).join('')}</cols>` : '';
    const hdr = `<row r="1" ht="24" customHeight="1">${cols.map((c, i) => `<c r="${colLetter(i)}1" t="s" s="1"><v>${intern(c.header)}</v></c>`).join('')}</row>`;
    const body = rows.map((row, ri) => {
      const er = ri + 2;
      return `<row r="${er}">${cols.map((_, ci) => {
        const rc = `${colLetter(ci)}${er}`, v = ci < row.length ? row[ci] : '';
        if (v && v.__kind === 'formula') return `<c r="${rc}" s="${v.styleIndex}"><f>${String(v.formula).replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;')}</f><v>${Number(v.cachedValue || 0)}</v></c>`;
        if (v && v.__kind === 'num') return `<c r="${rc}" s="${v.styleIndex}"><v>${Number(v.value || 0)}</v></c>`;
        if (typeof v === 'number' && Number.isFinite(v)) return `<c r="${rc}" s="0"><v>${v}</v></c>`;
        return `<c r="${rc}" t="s" s="0"><v>${intern(v ?? '')}</v></c>`;
      }).join('')}</row>`;
    }).join('');
    const af = sh.enableAutoFilter !== false && cols.length ? `<autoFilter ref="A1:${lc}${rows.length + 1}"/>` : '';
    return { name: `xl/worksheets/sheet${sIdx + 1}.xml`, data: `<?xml version="1.0" encoding="UTF-8" standalone="yes"?>\n<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>${hdr}${body}</sheetData>${af}</worksheet>` };
  });
  const stylesXml = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><fonts count="2"><font><sz val="10"/><name val="Microsoft JhengHei"/></font><font><b/><sz val="10"/><color rgb="FFFFFFFF"/><name val="Microsoft JhengHei"/></font></fonts><fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF064E3B"/></patternFill></fill></fills><borders count="1"><border/></borders><cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs><cellXfs count="8"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="1" fillId="2" borderId="0" xfId="0" applyFont="1" applyFill="1"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="10" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/></cellXfs></styleSheet>`;
  const wbXml = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/relationships"><sheets>${sheets.map((sh, i) => `<sheet name="${sanitizeXmlText(sh.safeName)}" sheetId="${i + 1}" r:id="rId${i + 1}"/>`).join('')}</sheets></workbook>`;
  const wbRels = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">${sheets.map((_, i) => `<Relationship Id="rId${i + 1}" Type="http://schemas.openxmlformats.org/officeDocument/relationships/worksheet" Target="worksheets/sheet${i + 1}.xml"/>`).join('')}<Relationship Id="rId${sheets.length + 1}" Type="http://schemas.openxmlformats.org/officeDocument/relationships/styles" Target="styles.xml"/><Relationship Id="rId${sheets.length + 2}" Type="http://schemas.openxmlformats.org/officeDocument/relationships/sharedStrings" Target="sharedStrings.xml"/></Relationships>`;
  const rootRels = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>`;
  const ctXml = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/><Override PartName="/xl/sharedStrings.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml"/>${sheets.map((_, i) => `<Override PartName="/xl/worksheets/sheet${i + 1}.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>`).join('')}</Types>`;
  const sstXml = `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><sst xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" count="${sst.length}" uniqueCount="${sst.length}">${sst.map(x => `<si><t xml:space="preserve">${x}</t></si>`).join('')}</sst>`;

  fs.mkdirSync(path.dirname(path.resolve(filePath)), { recursive: true });
  fs.writeFileSync(filePath, buildZip([
    { name: '[Content_Types].xml', data: ctXml }, { name: '_rels/.rels', data: rootRels },
    { name: 'xl/workbook.xml', data: wbXml }, { name: 'xl/_rels/workbook.xml.rels', data: wbRels },
    { name: 'xl/styles.xml', data: stylesXml }, { name: 'xl/sharedStrings.xml', data: sstXml },
    ...sfiles
  ]));
}
