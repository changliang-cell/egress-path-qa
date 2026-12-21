using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Text;
using EgressPathQA.Models;

namespace EgressPathQA.Engine
{
    public static class EgressXlsxExporter
    {
        private sealed class XlsxFormulaCell
        {
            public string Formula { get; }
            public double CachedValue { get; }
            public int StyleIndex { get; }

            public XlsxFormulaCell(string formula, double cachedValue, int styleIndex = 6)
            {
                Formula = formula ?? "";
                CachedValue = cachedValue;
                StyleIndex = styleIndex;
            }
        }

        private sealed class XlsxStyledNumber
        {
            public double Value { get; }
            public int StyleIndex { get; }

            public XlsxStyledNumber(double value, int styleIndex = 6)
            {
                Value = value;
                StyleIndex = styleIndex;
            }
        }

        private sealed class ColumnSpec
        {
            public string Header { get; }
            public int Width { get; }

            public ColumnSpec(string header, int width)
            {
                Header = header;
                Width = width;
            }
        }

        private sealed class SheetSpec
        {
            public string Name { get; set; } = "";
            public string SafeName { get; set; } = "";
            public List<ColumnSpec> Columns { get; set; } = new List<ColumnSpec>();
            public List<object[]> Rows { get; set; } = new List<object[]>();
            public int? RowSeverityColIndex { get; set; }
            public bool EnableAutoFilter { get; set; } = true;
            public int? AutoFilterLastRowOverride { get; set; }
        }

        public static string SanitizeFormulaText(string formula)
        {
            if (string.IsNullOrEmpty(formula)) return string.Empty;
            return formula.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
        }

        public static string SanitizeXmlText(object val)
        {
            if (val == null) return string.Empty;
            string s = Convert.ToString(val, CultureInfo.InvariantCulture) ?? string.Empty;
            StringBuilder sb = new StringBuilder(s.Length);
            for (int i = 0; i < s.Length; i++)
            {
                char ch = s[i];
                if (ch == '\r') continue;
                if (ch < 0x20 && ch != '\n' && ch != '\t') continue;
                if (ch == '&') sb.Append("&amp;");
                else if (ch == '<') sb.Append("&lt;");
                else if (ch == '>') sb.Append("&gt;");
                else if (ch == '"') sb.Append("&quot;");
                else if (ch == '\'') sb.Append("&apos;");
                else sb.Append(ch);
            }
            return sb.ToString();
        }

        private static string SanitizeSheetName(string name, HashSet<string> usedNames)
        {
            string raw = string.IsNullOrWhiteSpace(name) ? "Sheet" : name;
            StringBuilder sb = new StringBuilder(raw.Length);
            foreach (char ch in raw)
            {
                if (ch < 0x20 || ch == ':' || ch == '\\' || ch == '/' || ch == '?' || ch == '*' || ch == '[' || ch == ']')
                    sb.Append('_');
                else
                    sb.Append(ch);
            }
            string clean = sb.ToString().Trim();
            if (clean.Length == 0) clean = "Sheet";
            if (clean.Length > 31) clean = clean.Substring(0, 31);
            string cand = clean;
            int idx = 1;
            while (usedNames.Contains(cand))
            {
                string suf = "_" + idx++;
                cand = (clean.Length > 31 - suf.Length ? clean.Substring(0, 31 - suf.Length) : clean) + suf;
            }
            usedNames.Add(cand);
            return cand;
        }

        private static string ColLetter(int colIndexZeroBased)
        {
            int n = colIndexZeroBased + 1;
            string s = "";
            while (n > 0)
            {
                int rem = (n - 1) % 26;
                s = (char)('A' + rem) + s;
                n = (n - 1) / 26;
            }
            return s;
        }

        private static int ResolveSeverityStyle(object val)
        {
            if (val == null) return 0;
            string s = Convert.ToString(val, CultureInfo.InvariantCulture)?.Trim().ToUpperInvariant() ?? "";
            if (s == "BLOCKER" || s == "FAIL") return 2;
            if (s == "WARNING" || s == "WARN") return 3;
            if (s == "INFO") return 4;
            if (s == "PASS" || s == "OK") return 5;
            return 0;
        }

        public static void Export(EgressAuditResult result, string filePath)
        {
            if (result == null) throw new ArgumentNullException(nameof(result));
            List<SheetSpec> sheets = BuildSheets(result);
            WriteWorkbook(filePath, sheets);
        }

        private static List<SheetSpec> BuildSheets(EgressAuditResult result)
        {
            EgressAuditMeta m = result.Meta ?? new EgressAuditMeta();
            EgressAuditSummary s = result.Summary ?? new EgressAuditSummary();
            List<EgressRoomPathResult> paths = result.RoomPaths ?? new List<EgressRoomPathResult>();
            int lastPathRow = paths.Count + 1;
            const string pathSheetName = "02_各居室步距清冊";

            SheetSpec s1 = new SheetSpec
            {
                Name = "01_避難總覽摘要",
                EnableAutoFilter = false,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("避難檢核指標", 28),
                    new ColumnSpec("數值 / 實測", 24),
                    new ColumnSpec("說明", 52)
                },
                Rows = new List<object[]>
                {
                    new object[] { "專案名稱", m.DocumentTitle, "目前開啟之 Revit 模型" },
                    new object[] { "法規規則基準", m.ProfileName, "建技規 §90-1 / §93 / §95 / §97" },
                    new object[] { "產出時間", m.GeneratedAt, "耗時 " + m.ElapsedMs + " ms" },
                    new object[] { "檢討樓層數", s.FloorCount, "含可居室或出口之樓層" },
                    new object[] { "檢討居室路徑數", s.RoomPathCount, "採最不利角隅點繞牆 A* 路徑" },
                    new object[] { "全案最不利步行距離 (m)", paths.Count > 0 ? (object)new XlsxFormulaCell($"MAX('{pathSheetName}'!F2:F{lastPathRow})", s.WorstWalkingDistM, 6) : s.WorstWalkingDistM, s.WorstRoomLabel },
                    new object[] { "最大重複步行距離 (m)", paths.Count > 0 ? (object)new XlsxFormulaCell($"MAX('{pathSheetName}'!I2:I{lastPathRow})", s.WorstCommonPathM, 6) : s.WorstCommonPathM, "建技規 §95 二方向重疊段" },
                    new object[] { "出口／安全梯門檢查數", s.ExitDoorCount, "逆向開啟異常：" + s.WrongSwingDoorCount + " 扇" },
                    new object[] { "BLOCKER / WARNING / INFO", $"{s.BlockerCount} / {s.WarningCount} / {s.InfoCount}", "BLOCKER 須全面排除始得送審" }
                }
            };

            List<object[]> s2Rows = new List<object[]>();
            for (int i = 0; i < paths.Count; i++)
            {
                EgressRoomPathResult rp = paths[i];
                int r = i + 2;
                s2Rows.Add(new object[]
                {
                    rp.LevelName,
                    rp.PathCode,
                    rp.RoomLabel,
                    new XlsxStyledNumber(rp.RoomAreaSqm, 6),
                    rp.NearestExitName,
                    new XlsxStyledNumber(rp.DistanceAM, 6),
                    new XlsxStyledNumber(rp.LimitM, 6),
                    rp.SecondExitName,
                    new XlsxStyledNumber(rp.CommonPathM, 6),
                    new XlsxStyledNumber(rp.CommonLimitM, 6),
                    new XlsxFormulaCell($"IF(G{r}>0,F{r}/G{r},0)", rp.LimitM > 0 ? rp.DistanceAM / rp.LimitM : 0.0, 7),
                    rp.Status
                });
            }

            SheetSpec s2 = new SheetSpec
            {
                Name = pathSheetName,
                RowSeverityColIndex = 11,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("樓層", 10), new ColumnSpec("編號", 13), new ColumnSpec("居室名稱", 22),
                    new ColumnSpec("面積(m²)", 12), new ColumnSpec("最近出口", 18), new ColumnSpec("步行距離(m)", 14),
                    new ColumnSpec("法定上限(m)", 14), new ColumnSpec("次近出口", 18), new ColumnSpec("重複步距(m)", 14),
                    new ColumnSpec("重複上限(m)", 14), new ColumnSpec("步距使用率", 13), new ColumnSpec("判定", 11)
                },
                Rows = s2Rows
            };

            List<EgressFloorSummaryRow> floors = result.FloorSummaries ?? new List<EgressFloorSummaryRow>();
            List<object[]> s3Rows = new List<object[]>();
            for (int i = 0; i < floors.Count; i++)
            {
                EgressFloorSummaryRow fl = floors[i];
                int r = i + 2;
                s3Rows.Add(new object[]
                {
                    fl.LevelName,
                    fl.HabitableRoomCount,
                    new XlsxStyledNumber(fl.HabitableAreaSqm, 6),
                    fl.ExitCount,
                    fl.RequireTwoExits ? "是" : "否",
                    new XlsxStyledNumber(fl.FloorDiagonalM, 6),
                    new XlsxStyledNumber(fl.MaxExitSeparationM, 6),
                    new XlsxStyledNumber(fl.RequiredSeparationM, 6),
                    new XlsxFormulaCell($"IF(F{r}>0,G{r}/F{r},0)", fl.FloorDiagonalM > 0 ? fl.MaxExitSeparationM / fl.FloorDiagonalM : 0.0, 7),
                    new XlsxStyledNumber(fl.MaxWalkingDistM, 6),
                    fl.Status
                });
            }

            SheetSpec s3 = new SheetSpec
            {
                Name = "03_二方向與樓梯分離",
                RowSeverityColIndex = 10,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("樓層", 10), new ColumnSpec("居室數", 9), new ColumnSpec("居室面積(m²)", 14),
                    new ColumnSpec("出口群組數", 12), new ColumnSpec("須雙方向", 10), new ColumnSpec("對角線(m)", 12),
                    new ColumnSpec("梯距(m)", 12), new ColumnSpec("要求分離(m)", 14), new ColumnSpec("分離比", 11),
                    new ColumnSpec("最大步距(m)", 13), new ColumnSpec("狀態", 11)
                },
                Rows = s3Rows
            };

            List<object[]> s4Rows = new List<object[]>();
            foreach (EgressDoorCheckRow d in (result.DoorChecks ?? new List<EgressDoorCheckRow>()))
            {
                s4Rows.Add(new object[]
                {
                    d.LevelName, d.SpaceLocation, d.DoorLabel, d.Kind,
                    new XlsxStyledNumber(d.WidthCm, 6), new XlsxStyledNumber(d.MinWidthCm, 6),
                    d.SwingText, d.Status
                });
            }

            SheetSpec s4 = new SheetSpec
            {
                Name = "04_出口門與排煙室",
                RowSeverityColIndex = 7,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("樓層", 10), new ColumnSpec("所在空間", 26), new ColumnSpec("門編號/名稱", 24), new ColumnSpec("類型", 16),
                    new ColumnSpec("實測寬(cm)", 13), new ColumnSpec("門檻(cm)", 13), new ColumnSpec("開啟方向檢核", 28),
                    new ColumnSpec("判定", 11)
                },
                Rows = s4Rows
            };

            List<object[]> s5Rows = new List<object[]>();
            foreach (EgressIssueItem iss in (result.Issues ?? new List<EgressIssueItem>()))
            {
                s5Rows.Add(new object[]
                {
                    iss.Code, iss.Group, iss.Severity, iss.CodeArticle, iss.Level,
                    iss.SpaceLocation, iss.ElementName, iss.ElementIdText, iss.MeasuredValue, iss.LimitValue,
                    iss.Message, iss.Suggestion, "", "待處理", ""
                });
            }

            SheetSpec s5 = new SheetSpec
            {
                Name = "05_待修正簽核清單",
                RowSeverityColIndex = 2,
                Columns = new List<ColumnSpec>
                {
                    new ColumnSpec("規則碼", 22), new ColumnSpec("群組", 8), new ColumnSpec("等級", 11),
                    new ColumnSpec("法規依據", 18), new ColumnSpec("樓層", 10), new ColumnSpec("所在空間", 26), new ColumnSpec("元件名稱", 26),
                    new ColumnSpec("ElementId", 14), new ColumnSpec("實測值", 18), new ColumnSpec("基準值", 18),
                    new ColumnSpec("異常說明", 44), new ColumnSpec("建議處置", 40), new ColumnSpec("責任人", 12),
                    new ColumnSpec("狀態", 12), new ColumnSpec("覆核", 12)
                },
                Rows = s5Rows
            };

            return new List<SheetSpec> { s1, s2, s3, s4, s5 };
        }

        private static void WriteWorkbook(string filePath, List<SheetSpec> sheets)
        {
            HashSet<string> usedNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (SheetSpec sh in sheets) sh.SafeName = SanitizeSheetName(sh.Name, usedNames);

            List<string> sharedStrings = new List<string>();
            Dictionary<string, int> stringMap = new Dictionary<string, int>(StringComparer.Ordinal);
            int Intern(string str)
            {
                string clean = SanitizeXmlText(str);
                if (stringMap.TryGetValue(clean, out int ex)) return ex;
                int id = sharedStrings.Count;
                sharedStrings.Add(clean);
                stringMap[clean] = id;
                return id;
            }

            List<KeyValuePair<string, string>> sheetFiles = new List<KeyValuePair<string, string>>();
            for (int sIdx = 0; sIdx < sheets.Count; sIdx++)
            {
                SheetSpec sh = sheets[sIdx];
                int colCount = Math.Max(sh.Columns.Count, 1);
                string lastCol = ColLetter(colCount - 1);
                int lastRow = sh.AutoFilterLastRowOverride ?? (sh.Rows.Count + 1);

                StringBuilder colsSb = new StringBuilder();
                if (sh.Columns.Count > 0)
                {
                    colsSb.Append("<cols>");
                    for (int i = 0; i < sh.Columns.Count; i++)
                    {
                        colsSb.Append("<col min=\"").Append(i + 1).Append("\" max=\"").Append(i + 1)
                              .Append("\" width=\"").Append(sh.Columns[i].Width > 0 ? sh.Columns[i].Width : 18).Append("\" customWidth=\"1\"/>");
                    }
                    colsSb.Append("</cols>");
                }

                StringBuilder headerSb = new StringBuilder();
                for (int cIdx = 0; cIdx < sh.Columns.Count; cIdx++)
                {
                    headerSb.Append("<c r=\"").Append(ColLetter(cIdx)).Append("1\" t=\"s\" s=\"1\"><v>")
                            .Append(Intern(sh.Columns[cIdx].Header ?? "")).Append("</v></c>");
                }

                StringBuilder bodySb = new StringBuilder();
                for (int rIdx = 0; rIdx < sh.Rows.Count; rIdx++)
                {
                    object[] row = sh.Rows[rIdx];
                    int er = rIdx + 2;
                    int sev = (sh.RowSeverityColIndex.HasValue && sh.RowSeverityColIndex.Value < row.Length)
                        ? ResolveSeverityStyle(row[sh.RowSeverityColIndex.Value]) : 0;

                    bodySb.Append("<row r=\"").Append(er).Append("\">");
                    for (int cIdx = 0; cIdx < sh.Columns.Count; cIdx++)
                    {
                        string rc = ColLetter(cIdx) + er;
                        object val = cIdx < row.Length ? row[cIdx] : "";
                        if (val is XlsxFormulaCell fc)
                        {
                            bodySb.Append("<c r=\"").Append(rc).Append("\" s=\"").Append(fc.StyleIndex).Append("\"><f>")
                                  .Append(SanitizeFormulaText(fc.Formula)).Append("</f><v>")
                                  .Append(fc.CachedValue.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        }
                        else if (val is XlsxStyledNumber sn)
                        {
                            bodySb.Append("<c r=\"").Append(rc).Append("\" s=\"").Append(sn.StyleIndex).Append("\"><v>")
                                  .Append(sn.Value.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        }
                        else if (val is int ii)
                        {
                            bodySb.Append("<c r=\"").Append(rc).Append("\" s=\"0\"><v>").Append(ii.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        }
                        else if (val is double dd && !double.IsNaN(dd) && !double.IsInfinity(dd))
                        {
                            bodySb.Append("<c r=\"").Append(rc).Append("\" s=\"6\"><v>").Append(dd.ToString(CultureInfo.InvariantCulture)).Append("</v></c>");
                        }
                        else
                        {
                            int st = (sh.RowSeverityColIndex.HasValue && cIdx == sh.RowSeverityColIndex.Value && sev != 0) ? sev : 0;
                            bodySb.Append("<c r=\"").Append(rc).Append("\" t=\"s\" s=\"").Append(st).Append("\"><v>")
                                  .Append(Intern(val == null ? "" : Convert.ToString(val, CultureInfo.InvariantCulture))).Append("</v></c>");
                        }
                    }
                    bodySb.Append("</row>");
                }

                string afXml = (sh.EnableAutoFilter && sh.Columns.Count > 0 && lastRow >= 1)
                    ? "<autoFilter ref=\"A1:" + lastCol + lastRow + "\"/>" : "";

                string xml = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n"
                    + "<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/relationships\">\n"
                    + "  <sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews>\n"
                    + "  <sheetFormatPr defaultRowHeight=\"20\"/>\n  " + colsSb + "\n"
                    + "  <sheetData><row r=\"1\" ht=\"24\" customHeight=\"1\">" + headerSb + "</row>" + bodySb + "</sheetData>\n  " + afXml + "\n</worksheet>";
                sheetFiles.Add(new KeyValuePair<string, string>("xl/worksheets/sheet" + (sIdx + 1) + ".xml", xml));
            }

            StringBuilder sstSb = new StringBuilder();
            sstSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n");
            sstSb.Append("<sst xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" count=\"").Append(sharedStrings.Count)
                 .Append("\" uniqueCount=\"").Append(sharedStrings.Count).Append("\">\n");
            foreach (string st in sharedStrings) sstSb.Append("  <si><t xml:space=\"preserve\">").Append(st).Append("</t></si>\n");
            sstSb.Append("</sst>");

            const string stylesXml = @"<?xml version=""1.0"" encoding=""UTF-8"" standalone=""yes""?>
<styleSheet xmlns=""http://schemas.openxmlformats.org/spreadsheetml/2006/main"">
  <fonts count=""6"">
    <font><sz val=""10""/><color rgb=""FF0F172A""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FFFFFFFF""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF991B1B""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF92400E""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF1E40AF""/><name val=""Microsoft JhengHei""/></font>
    <font><b/><sz val=""10""/><color rgb=""FF166534""/><name val=""Microsoft JhengHei""/></font>
  </fonts>
  <fills count=""7"">
    <fill><patternFill patternType=""none""/></fill>
    <fill><patternFill patternType=""gray125""/></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FF064E3B""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFFEE2E2""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFFEF3C7""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFDBEAFE""/></patternFill></fill>
    <fill><patternFill patternType=""solid""><fgColor rgb=""FFDCFCE7""/></patternFill></fill>
  </fills>
  <borders count=""2"">
    <border><left/><right/><top/><bottom/><diagonal/></border>
    <border><left style=""thin""><color rgb=""FFE2E8F0""/></left><right style=""thin""><color rgb=""FFE2E8F0""/></right><top style=""thin""><color rgb=""FFE2E8F0""/></top><bottom style=""thin""><color rgb=""FFE2E8F0""/></bottom><diagonal/></border>
  </borders>
  <cellStyleXfs count=""1""><xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""0""/></cellStyleXfs>
  <cellXfs count=""8"">
    <xf numFmtId=""0"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyBorder=""1"" applyAlignment=""1""><alignment vertical=""top"" wrapText=""1""/></xf>
    <xf numFmtId=""0"" fontId=""1"" fillId=""2"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center"" wrapText=""1""/></xf>
    <xf numFmtId=""0"" fontId=""2"" fillId=""3"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""3"" fillId=""4"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""4"" fillId=""5"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""0"" fontId=""5"" fillId=""6"" borderId=""1"" xfId=""0"" applyFont=""1"" applyFill=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""center"" vertical=""center""/></xf>
    <xf numFmtId=""4"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyNumberFormat=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""right"" vertical=""center""/></xf>
    <xf numFmtId=""10"" fontId=""0"" fillId=""0"" borderId=""1"" xfId=""0"" applyNumberFormat=""1"" applyBorder=""1"" applyAlignment=""1""><alignment horizontal=""right"" vertical=""center""/></xf>
  </cellXfs>
  <cellStyles count=""1""><cellStyle name=""Normal"" xfId=""0"" builtinId=""0""/></cellStyles>
</styleSheet>";

            StringBuilder wbSb = new StringBuilder();
            wbSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/relationships\">\n  <calcPr fullCalcOnLoad=\"1\"/>\n  <sheets>\n");
            for (int i = 0; i < sheets.Count; i++) wbSb.Append("    <sheet name=\"").Append(SanitizeXmlText(sheets[i].SafeName)).Append("\" sheetId=\"").Append(i + 1).Append("\" r:id=\"rId").Append(i + 1).Append("\"/>\n");
            wbSb.Append("  </sheets>\n</workbook>");

            StringBuilder wbRelsSb = new StringBuilder();
            wbRelsSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n");
            for (int i = 0; i < sheets.Count; i++) wbRelsSb.Append("  <Relationship Id=\"rId").Append(i + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/worksheet\" Target=\"worksheets/sheet").Append(i + 1).Append(".xml\"/>\n");
            wbRelsSb.Append("  <Relationship Id=\"rId").Append(sheets.Count + 1).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/styles\" Target=\"styles.xml\"/>\n");
            wbRelsSb.Append("  <Relationship Id=\"rId").Append(sheets.Count + 2).Append("\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/sharedStrings\" Target=\"sharedStrings.xml\"/>\n</Relationships>");

            const string rootRels = "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">\n  <Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>\n</Relationships>";

            StringBuilder ctSb = new StringBuilder();
            ctSb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>\n<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">\n  <Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>\n  <Default Extension=\"xml\" ContentType=\"application/xml\"/>\n  <Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>\n  <Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>\n  <Override PartName=\"/xl/sharedStrings.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sharedStrings+xml\"/>\n");
            for (int i = 0; i < sheets.Count; i++) ctSb.Append("  <Override PartName=\"/xl/worksheets/sheet").Append(i + 1).Append(".xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>\n");
            ctSb.Append("</Types>");

            string dir = Path.GetDirectoryName(filePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (File.Exists(filePath)) File.Delete(filePath);

            Encoding utf8NoBom = new UTF8Encoding(false);
            using (FileStream fs = new FileStream(filePath, FileMode.Create, FileAccess.ReadWrite, FileShare.None))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Create, false, utf8NoBom))
            {
                void Add(string name, string text)
                {
                    ZipArchiveEntry en = zip.CreateEntry(name, CompressionLevel.Optimal);
                    using (Stream st = en.Open())
                    using (StreamWriter sw = new StreamWriter(st, utf8NoBom)) sw.Write(text);
                }
                Add("[Content_Types].xml", ctSb.ToString());
                Add("_rels/.rels", rootRels);
                Add("xl/workbook.xml", wbSb.ToString());
                Add("xl/_rels/workbook.xml.rels", wbRelsSb.ToString());
                Add("xl/styles.xml", stylesXml);
                Add("xl/sharedStrings.xml", sstSb.ToString());
                foreach (KeyValuePair<string, string> kv in sheetFiles) Add(kv.Key, kv.Value);
            }
        }
    }
}
