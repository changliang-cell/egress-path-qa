#!/usr/bin/env node
import fs from 'node:fs';
import os from 'node:os';
import path from 'node:path';
import { fileURLToPath } from 'node:url';

const __dirname = path.dirname(fileURLToPath(import.meta.url));
const PACKAGE_ROOT = path.resolve(__dirname, '..');
const SKILL_SRC = path.join(PACKAGE_ROOT, 'skills', 'egress-path-audit');

function parseArgs(argv) {
  const o = { target: '', projectPath: '', force: false, dryRun: false };
  for (let i = 2; i < argv.length; i++) {
    const a = argv[i];
    if (a === '--force') o.force = true;
    else if (a === '--dry-run') o.dryRun = true;
    else if (a === '--target') o.target = argv[++i] || '';
    else if (a === '--project-path') o.projectPath = argv[++i] || '';
  }
  return o;
}

const opts = parseArgs(process.argv);
if (!['antigravity-plugin', 'antigravity-skill', 'claude', 'codex', 'project'].includes(opts.target)) {
  console.error('用法: node install.mjs --target antigravity-plugin|antigravity-skill|claude|codex|project [--project-path <dir>] [--dry-run]');
  process.exit(1);
}

const home = os.homedir();
const copyTree = (src, dst) => {
  if (opts.dryRun) { console.log(`[DryRun] ${src} -> ${dst}`); return; }
  fs.rmSync(dst, { recursive: true, force: true });
  fs.mkdirSync(path.dirname(dst), { recursive: true });
  fs.cpSync(src, dst, { recursive: true });
  console.log(`[OK] 已安裝: ${dst}`);
};

if (opts.target === 'antigravity-plugin') {
  const dest = path.join(home, '.gemini', 'config', 'plugins', 'egress-path-qa');
  if (opts.dryRun) console.log(`[DryRun] 將安裝 Plugin 至: ${dest}`);
  else {
    fs.rmSync(dest, { recursive: true, force: true });
    fs.mkdirSync(dest, { recursive: true });
    for (const item of ['plugin.json', 'AGENTS.md', 'GEMINI.md', 'CLAUDE.md', 'README.md', 'rules', 'templates', 'skills']) {
      const sp = path.join(PACKAGE_ROOT, item);
      if (fs.existsSync(sp)) fs.cpSync(sp, path.join(dest, item), { recursive: true });
    }
    console.log(`[OK] 已安裝 Plugin: ${dest}`);
  }
} else if (opts.target === 'antigravity-skill') copyTree(SKILL_SRC, path.join(home, '.gemini', 'config', 'skills', 'egress-path-audit'));
else if (opts.target === 'claude') copyTree(SKILL_SRC, path.join(home, '.claude', 'skills', 'egress-path-audit'));
else if (opts.target === 'codex') copyTree(SKILL_SRC, path.join(home, '.codex', 'skills', 'egress-path-audit'));
else if (opts.target === 'project') {
  const pr = path.resolve(opts.projectPath || '.');
  copyTree(SKILL_SRC, path.join(pr, '.agents', 'skills', 'egress-path-audit'));
}
