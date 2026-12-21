using System;
using System.Globalization;
using System.IO;
using System.Text;
using EgressPathQA.Models;
using Newtonsoft.Json;

namespace EgressPathQA.Engine
{
    public static class EgressHtmlExporter
    {
        private static string EscapeHtml(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            return s.Replace("&", "&amp;")
                    .Replace("<", "&lt;")
                    .Replace(">", "&gt;")
                    .Replace("\"", "&quot;")
                    .Replace("'", "&#39;");
        }

        public static void Export(EgressAuditResult result, string filePath)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.WriteAllText(filePath, Render(result), new UTF8Encoding(false));
        }

        public static string Render(EgressAuditResult result)
        {
            EgressAuditMeta m = result.Meta ?? new EgressAuditMeta();
            EgressAuditSummary s = result.Summary ?? new EgressAuditSummary();
            string embedded = JsonConvert.SerializeObject(result).Replace("</", "<\\/");

            string statusLabel = s.BlockerCount > 0 ? "不符避難法規 (含 BLOCKER)" : (s.WarningCount > 0 ? "須設計複核 (WARNING)" : "避難合規 (PASS)");
            string statusClass = s.BlockerCount > 0 ? "pill-blocker" : (s.WarningCount > 0 ? "pill-warning" : "pill-pass");

            string template = @"<!DOCTYPE html>
<html lang=""zh-Hant"">
<head>
  <meta charset=""UTF-8"">
  <meta name=""viewport"" content=""width=device-width, initial-scale=1.0"">
  <title>台灣建築逃生動線與步行距離 QA 儀表板 — __DOC_TITLE__</title>
  <style>
    :root { --bg:#f8fafc;--surface:#ffffff;--border:#e2e8f0;--text:#0f172a;--muted:#64748b;--accent:#059669;--blocker-bg:#fee2e2;--blocker-fg:#991b1b;--warning-bg:#fef3c7;--warning-fg:#92400e;--info-bg:#dbeafe;--info-fg:#1e40af;--pass-bg:#dcfce7;--pass-fg:#166534; }
    *{box-sizing:border-box}body{margin:0;font-family:""Microsoft JhengHei"",""Segoe UI"",sans-serif;background:var(--bg);color:var(--text);line-height:1.5}
    .container{max-width:1460px;margin:0 auto;padding:20px 24px 48px}
    .header{background:linear-gradient(135deg,#064e3b,#0f766e);color:#fff;padding:22px 26px;border-radius:14px;display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:18px}
    .header h1{margin:0 0 6px;font-size:21px}.meta-line{font-size:13px;color:#d1fae5;display:flex;flex-wrap:wrap;gap:14px}
    .pill{display:inline-block;padding:4px 10px;border-radius:999px;font-size:12px;font-weight:700;white-space:nowrap}
    .pill-blocker{background:var(--blocker-bg);color:var(--blocker-fg)}.pill-warning{background:var(--warning-bg);color:var(--warning-fg)}.pill-info{background:var(--info-bg);color:var(--info-fg)}.pill-pass{background:var(--pass-bg);color:var(--pass-fg)}
    .kpi-grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(195px,1fr));gap:14px;margin:18px 0}
    .kpi-card{background:var(--surface);border:1px solid var(--border);border-radius:12px;padding:14px 16px}
    .kpi-title{font-size:12px;color:var(--muted);font-weight:600}.kpi-val{font-size:22px;font-weight:800;margin-top:4px}.kpi-sub{font-size:12px;color:var(--muted);margin-top:2px}
    .tabs{display:flex;gap:8px;border-bottom:2px solid var(--border);margin-bottom:14px;flex-wrap:wrap}
    .tab-btn{border:none;background:transparent;padding:10px 16px;font-size:14px;font-weight:700;color:var(--muted);cursor:pointer;border-bottom:3px solid transparent;margin-bottom:-2px;font-family:inherit}
    .tab-btn.active{color:var(--accent);border-bottom-color:var(--accent)}.tab-pane{display:none}.tab-pane.active{display:block}
    .toolbar{display:flex;flex-wrap:wrap;gap:10px;align-items:center;margin-bottom:12px;background:var(--surface);padding:12px 14px;border:1px solid var(--border);border-radius:10px}
    .toolbar input,.toolbar select{padding:7px 11px;border:1px solid #cbd5e1;border-radius:8px;font-size:13px;font-family:inherit;background:#fff}.toolbar input{min-width:240px;flex:1}
    .table-wrap{background:var(--surface);border:1px solid var(--border);border-radius:12px;overflow:auto;max-height:660px}
    table{width:100%;border-collapse:collapse;font-size:13px}th,td{padding:9px 12px;border-bottom:1px solid var(--border);text-align:left;vertical-align:top}
    th{background:#f1f5f9;position:sticky;top:0;z-index:2;font-weight:700;white-space:nowrap}.mono{font-family:ui-monospace,Consolas,monospace;font-size:12px}.num{text-align:right;font-family:ui-monospace,Consolas,monospace}
  </style>
</head>
<body>
<div class=""container"">
  <div class=""header"">
    <div>
      <h1>台灣建築逃生動線與步行距離 QA 檢核儀表板（建技規 §90-1 · §93 · §95 · §97）</h1>
      <div class=""meta-line"">
        <span>專案：<strong>__DOC_TITLE__</strong></span>
        <span>規則檔：<strong>__PROFILE_NAME__</strong></span>
        <span>產出時間：__GENERATED_AT__</span>
      </div>
    </div>
    <span class=""pill __STATUS_CLASS__"" style=""font-size:14px;padding:8px 16px"">__STATUS_LABEL__</span>
  </div>

  <div class=""kpi-grid"">
    <div class=""kpi-card""><div class=""kpi-title"">最不利步行距離 (§93)</div><div class=""kpi-val"">__WORST_DIST__ m</div><div class=""kpi-sub"">__WORST_ROOM__</div></div>
    <div class=""kpi-card""><div class=""kpi-title"">最大重複步行距離 (§95)</div><div class=""kpi-val"">__WORST_COMMON__ m</div><div class=""kpi-sub"">各居室二方向重疊段</div></div>
    <div class=""kpi-card""><div class=""kpi-title"">檢討居室路徑數</div><div class=""kpi-val"">__PATH_CNT__</div><div class=""kpi-sub"">涵蓋 __FLOOR_CNT__ 個樓層</div></div>
    <div class=""kpi-card""><div class=""kpi-title"">出口門開向檢查 (§97)</div><div class=""kpi-val"">__DOOR_CNT__ 扇</div><div class=""kpi-sub"">逆向開啟異常 __WRONG_DOOR__ 扇</div></div>
    <div class=""kpi-card""><div class=""kpi-title"">BLOCKER / WARNING / INFO</div><div class=""kpi-val""><span style=""color:#dc2626"">__BLK_CNT__</span> / <span style=""color:#d97706"">__WRN_CNT__</span> / <span style=""color:#2563eb"">__INF_CNT__</span></div><div class=""kpi-sub"">純唯讀模型檢核</div></div>
  </div>

  <div class=""tabs"">
    <button class=""tab-btn active"" data-tab=""issues"">待修正清單 (<span id=""issueCnt"">0</span>)</button>
    <button class=""tab-btn"" data-tab=""paths"">各居室步行距離清冊 (__PATH_CNT__)</button>
    <button class=""tab-btn"" data-tab=""floors"">二方向與安全梯分離 (__FLOOR_CNT__)</button>
    <button class=""tab-btn"" data-tab=""doors"">避難門開向與淨寬 (__DOOR_CNT__)</button>
  </div>

  <div id=""tab-issues"" class=""tab-pane active"">
    <div class=""toolbar""><input type=""text"" id=""qSearch"" placeholder=""搜尋樓層、居室、門號或規則碼...""><select id=""qSev""><option value="""">全部等級</option><option value=""BLOCKER"">BLOCKER</option><option value=""WARNING"">WARNING</option><option value=""INFO"">INFO</option></select></div>
    <div class=""table-wrap""><table><thead><tr><th>規則碼</th><th>群組</th><th>等級</th><th>法規</th><th>樓層</th><th>所在空間</th><th>元件名稱</th><th>實測 / 基準</th><th>異常說明</th><th>建議處置</th></tr></thead><tbody id=""tbIssues""></tbody></table></div>
  </div>
  <div id=""tab-paths"" class=""tab-pane""><div class=""table-wrap""><table><thead><tr><th>樓層</th><th>編號</th><th>居室名稱</th><th class=""num"">面積(m²)</th><th>最近出口</th><th class=""num"">步行距離(m)</th><th class=""num"">法定上限(m)</th><th>次近出口</th><th class=""num"">重複步距(m)</th><th>判定</th></tr></thead><tbody id=""tbPaths""></tbody></table></div></div>
  <div id=""tab-floors"" class=""tab-pane""><div class=""table-wrap""><table><thead><tr><th>樓層</th><th class=""num"">居室數</th><th class=""num"">居室面積</th><th class=""num"">出口群組數</th><th>須雙方向</th><th class=""num"">對角線(m)</th><th class=""num"">梯距(m)</th><th class=""num"">要求分離(m)</th><th class=""num"">最大步距(m)</th><th>狀態</th></tr></thead><tbody id=""tbFloors""></tbody></table></div></div>
  <div id=""tab-doors"" class=""tab-pane""><div class=""table-wrap""><table><thead><tr><th>樓層</th><th>所在空間</th><th>門編號/名稱</th><th>類型</th><th class=""num"">實測寬(cm)</th><th class=""num"">門檻(cm)</th><th>開啟方向檢核</th><th>判定</th></tr></thead><tbody id=""tbDoors""></tbody></table></div></div>
</div>
<script id=""qaData"" type=""application/json"">__EMBEDDED_JSON__</script>
<script>
const D=JSON.parse(document.getElementById('qaData').textContent);
function esc(v){return String(v??'').replace(/&/g,'&amp;').replace(/</g,'&lt;').replace(/>/g,'&gt;').replace(/""/g,'&quot;');}
function pill(s){const u=String(s||'').toUpperCase();const c=u==='BLOCKER'?'pill-blocker':(u==='WARNING'?'pill-warning':(u==='INFO'?'pill-info':'pill-pass'));return '<span class=""pill '+c+'"">'+esc(u)+'</span>';}
document.querySelectorAll('.tab-btn').forEach(b=>b.addEventListener('click',()=>{document.querySelectorAll('.tab-btn').forEach(x=>x.classList.remove('active'));document.querySelectorAll('.tab-pane').forEach(x=>x.classList.remove('active'));b.classList.add('active');document.getElementById('tab-'+b.dataset.tab).classList.add('active');}));
function renderIssues(){
  const q=document.getElementById('qSearch').value.trim().toLowerCase(),sv=document.getElementById('qSev').value;
  const rows=(D.issues||[]).filter(i=>(!sv||i.severity===sv)&&(!q||JSON.stringify(i).toLowerCase().includes(q)));
  document.getElementById('issueCnt').textContent=rows.length;
  document.getElementById('tbIssues').innerHTML=rows.map(i=>'<tr><td class=""mono"">'+esc(i.code)+'</td><td>'+esc(i.group)+'</td><td>'+pill(i.severity)+'</td><td>'+esc(i.codeArticle)+'</td><td>'+esc(i.level)+'</td><td>'+esc(i.spaceLocation)+'</td><td>'+esc(i.elementName)+'</td><td class=""mono"">'+esc(i.measuredValue)+' / '+esc(i.limitValue)+'</td><td>'+esc(i.message)+'</td><td>'+esc(i.suggestion)+'</td></tr>').join('');
}
document.getElementById('qSearch').addEventListener('input',renderIssues);document.getElementById('qSev').addEventListener('change',renderIssues);renderIssues();
document.getElementById('tbPaths').innerHTML=(D.roomPaths||[]).map(r=>'<tr><td>'+esc(r.levelName)+'</td><td class=""mono"">'+esc(r.pathCode)+'</td><td>'+esc(r.roomLabel)+'</td><td class=""num"">'+Number(r.roomAreaSqm||0).toFixed(2)+'</td><td>'+esc(r.nearestExitName)+'</td><td class=""num""><strong>'+Number(r.distanceAM||0).toFixed(2)+'</strong></td><td class=""num"">'+Number(r.limitM||0).toFixed(1)+'</td><td>'+esc(r.secondExitName)+'</td><td class=""num"">'+Number(r.commonPathM||0).toFixed(2)+'</td><td>'+pill(r.status)+'</td></tr>').join('');
document.getElementById('tbFloors').innerHTML=(D.floorSummaries||[]).map(f=>'<tr><td><strong>'+esc(f.levelName)+'</strong></td><td class=""num"">'+f.habitableRoomCount+'</td><td class=""num"">'+Number(f.habitableAreaSqm||0).toFixed(2)+'</td><td class=""num"">'+f.exitCount+'</td><td>'+(f.requireTwoExits?'是':'否')+'</td><td class=""num"">'+Number(f.floorDiagonalM||0).toFixed(2)+'</td><td class=""num"">'+Number(f.maxExitSeparationM||0).toFixed(2)+'</td><td class=""num"">'+Number(f.requiredSeparationM||0).toFixed(2)+'</td><td class=""num"">'+Number(f.maxWalkingDistM||0).toFixed(2)+'</td><td>'+pill(f.status)+'</td></tr>').join('');
document.getElementById('tbDoors').innerHTML=(D.doorChecks||[]).map(d=>'<tr><td>'+esc(d.levelName)+'</td><td>'+esc(d.spaceLocation)+'</td><td>'+esc(d.doorLabel)+'</td><td>'+esc(d.kind)+'</td><td class=""num"">'+Number(d.widthCm||0).toFixed(1)+'</td><td class=""num"">'+Number(d.minWidthCm||0).toFixed(1)+'</td><td>'+esc(d.swingText)+'</td><td>'+pill(d.status)+'</td></tr>').join('');
</script>
</body>
</html>";

            return template
                .Replace("__DOC_TITLE__", EscapeHtml(m.DocumentTitle))
                .Replace("__PROFILE_NAME__", EscapeHtml(m.ProfileName))
                .Replace("__GENERATED_AT__", EscapeHtml(m.GeneratedAt))
                .Replace("__STATUS_CLASS__", statusClass)
                .Replace("__STATUS_LABEL__", statusLabel)
                .Replace("__WORST_DIST__", s.WorstWalkingDistM.ToString("F2", CultureInfo.InvariantCulture))
                .Replace("__WORST_ROOM__", EscapeHtml(s.WorstRoomLabel))
                .Replace("__WORST_COMMON__", s.WorstCommonPathM.ToString("F2", CultureInfo.InvariantCulture))
                .Replace("__PATH_CNT__", s.RoomPathCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__FLOOR_CNT__", s.FloorCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__DOOR_CNT__", s.ExitDoorCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__WRONG_DOOR__", s.WrongSwingDoorCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__BLK_CNT__", s.BlockerCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__WRN_CNT__", s.WarningCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__INF_CNT__", s.InfoCount.ToString(CultureInfo.InvariantCulture))
                .Replace("__EMBEDDED_JSON__", embedded);
        }
    }
}
