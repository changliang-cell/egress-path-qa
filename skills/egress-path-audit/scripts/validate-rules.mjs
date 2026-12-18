#!/usr/bin/env node
import fs from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const RULES_DIR = path.resolve(__dirname, '..', 'rules');

export function validateEgressRules(obj, label = '<memory>') {
  const errors = [];
  if (!obj || typeof obj !== 'object') return [`${label}: 必須為 JSON 物件`];
  if (!obj.profileName) errors.push(`${label}: 缺少 profileName`);
  const l = obj.limits;
  if (!l || typeof l !== 'object') errors.push(`${label}: 缺少 limits`);
  else {
    for (const k of ['maxWalkingDistanceM', 'windowlessOrBasementLimitM', 'commonPathRatio', 'minExitDoorWidthCm', 'minSmokeLobbyAreaSqm']) {
      if (typeof l[k] !== 'number' || Number.isNaN(l[k]) || l[k] <= 0) errors.push(`${label}: limits.${k} 須為正數`);
    }
  }
  if (!obj.keywords || !Array.isArray(obj.keywords.stairExitKeywords) || obj.keywords.stairExitKeywords.length === 0) {
    errors.push(`${label}: keywords.stairExitKeywords 不可為空`);
  }
  return errors;
}

function main() {
  const arg = process.argv[2];
  const files = arg ? [path.resolve(arg)] : fs.readdirSync(RULES_DIR).filter(f => f.endsWith('.json')).sort().map(f => path.join(RULES_DIR, f));
  let bad = 0;
  for (const f of files) {
    const obj = JSON.parse(fs.readFileSync(f, 'utf8'));
    const errs = validateEgressRules(obj, path.basename(f));
    if (errs.length > 0) { bad += errs.length; errs.forEach(e => console.error('[FAIL]', e)); }
    else console.log(`[OK] ${path.basename(f)} 驗證通過 (步行上限 ${obj.limits.maxWalkingDistanceM}m)`);
  }
  if (bad > 0) process.exit(1);
}

if (process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)) main();
