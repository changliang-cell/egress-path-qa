# Revit PathOfTravel 步距圖面生成 SOP
1. 共用參數（[EgressPath_SharedParams.txt](../../../templates/EgressPath_SharedParams.txt)）綁定至 `OST_PathOfTravelLines`：`步距檢討編號`、`步距法定上限`、`避難方向判定`、`重複步行距離`。
2. 為各目標樓層複製建立 `步行距離檢討 {Level}` 平面圖（`1:200`）。
3. 由各居室最遠角隅點呼叫 `PathOfTravel.Create(view, start, exit)`，遇障礙未能產生時改用 A\* `DetailCurve` 備援並記 `[FALLBACK]`。
4. 依實測狀態套用綠 (`PASS`)／橘 (`WARNING`)／紅 (`BLOCKER`) 投影線覆寫，並疊繪 §95 重複步距紫色虛線與 `步行距離檢討明細表`。
