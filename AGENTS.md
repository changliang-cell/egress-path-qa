# AGENTS.md — 台灣建築逃生動線與步行距離檢核及步距圖面生成專案憲章

1. **檢核純唯讀（0 Revit Transaction）**：`EgressAuditEngine.cs`、`EgressGridRouter.cs`、`EgressRuleEvaluator.cs` 與 `egress-audit-engine.mjs` 禁止任何模型修改。
2. **圖面建置隔離**：`步距檢討圖 一鍵生成` 僅於獨立按鈕經二次確認後於單一 `Transaction` 內建立 `步行距離檢討` 平面、原生 `PathOfTravel` / A\* 備援詳圖線、紫色虛線重複段、圖例與明細表。
3. **法規依據**：《建築技術規則建築設計施工編》§90-1（避難層出入口總寬度）、§93（步行距離 `50 m` / `30 m`）、§95（二方向避難、重複步距 `≤ 1/2`、雙梯分離對角線 `1/2` 或撒水 `1/3`）、§97（特別安全梯排煙室面積 `≥ 4/10 m²` 與避難方向外推開門）。
4. **雙引擎與離線完整性**：C# 與 Node.js 規則一致；HTML 報告無外連網址且完成 XSS 跳脫；`.xlsx` 必須內建 `<f>` 活公式並通過 XML 解析。
