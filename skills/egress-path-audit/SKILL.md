---
name: egress-path-audit
description: >-
  執行台灣建築逃生動線與步行距離 QA/QC 檢核（§93 步行距離、§95 二方向避難／重複步行距離／雙梯分離、
  §97 排煙室面積與安全梯門開啟方向、§90-1 避難層出口總寬）及步行距離檢討平面生成。
  當使用者提到逃生動線、步行距離、步距檢討、二方向避難、重複步距或安全梯門開向時啟用。
---

# 台灣建築逃生動線與步行距離 QA 技能（`egress-path-audit`）

1. **選取用途法規基準**：辦公一般 (`tw-egress-office-commercial.preset.json`)、集合住宅 H-2 (`tw-egress-residential-h2.preset.json`) 或商場高層從嚴 (`tw-egress-assembly-highrise.preset.json`)。
2. **唯讀計算與檢核**：
   - 依居室邊界角隅最遠點計算繞牆 A\* 路徑至最近與次近獨立直通梯群組；
   - 檢核 **`EG-01` ~ `EG-06`**，產出 `egress-qa-report.html` 與 5 工作表 `egress-qa-signoff.xlsx`。
3. **步距檢討圖建置（須經確認）**：使用原生 `PathOfTravel.Create`（含 A\* 備援詳圖線）、狀態著色與 §95 重複段紫色虛線標示。

參閱：[01-tw-egress-regulations.md](./references/01-tw-egress-regulations.md)、[02-revit-path-of-travel-sop.md](./references/02-revit-path-of-travel-sop.md)、[03-audit-checklist-eg01-eg06.md](./references/03-audit-checklist-eg01-eg06.md)、[04-universal-manual-audit-prompt.md](./references/04-universal-manual-audit-prompt.md)。
