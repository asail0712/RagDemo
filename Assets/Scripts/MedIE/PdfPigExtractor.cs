using MedIE;
using Newtonsoft.Json;
using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using UglyToad.PdfPig;

using Formatting = Newtonsoft.Json.Formatting;

namespace MedIE
{
    /// <summary>
    /// 新版 PDF 擷取器：
    /// 1) 修正 \p{IsHan} 在部分 .NET/Unity 環境不支援造成的 Regex 例外。
    /// 2) 以 Lazy Regex + Fallback Unicode 範圍提高相容性。
    /// 3) 讀取後先行文字正規化（Normalize(KC) + 空白清理）。
    /// </summary>
    public static class PdfPigExtractor
    {
        // ==== 小工具：取 snippet ====
        private static string Snip(string text, int start, int end, int pad = 30)
        {
            int s = Math.Max(0, start - pad);
            int e = Math.Min(text.Length, end + pad);
            return text.Substring(s, e - s).Replace("\r", " ").Replace("\n", " ");
        }

        // ==== 文字前處理：正規化 + 空白清理 ====
        private static string PreprocessText(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return string.Empty;

            var t = raw.Normalize(NormalizationForm.FormKC)
                       .Replace('\u00A0', ' ') // NBSP
                       .Replace('\u3000', ' '); // 全形空白

            // 統一行尾
            t = t.Replace("\r\n", "\n").Replace('\r', '\n');

            // 壓縮多重空白：保留換行語義
            // （視需求可更積極壓縮空白）
            return Regex.Replace(t, "[ \t]+", " ");
        }

        // ==== 1) 讀 PDF 成為單一文本（附頁界線） ====
        public static string PdfToText(string pdfPath)
        {
            var sb = new StringBuilder();
            using var doc = PdfDocument.Open(pdfPath);
            for (int i = 1; i <= doc.NumberOfPages; i++)
            {
                var page = doc.GetPage(i);
                string pageText = page.Text ?? string.Empty;
                sb.AppendLine(pageText);
                if (i < doc.NumberOfPages)
                    sb.AppendLine($"\n<<<PAGE_BREAK_{i}>>>\n");
            }
            return sb.ToString();
        }

        // ==== 2) 規則抽取（Regex 與既有 Console 版一致，並增強相容性） ====
        private static readonly Regex icdRe = new(@"[A-TV-Z][0-9]{2}(?:\.[0-9A-TV-Z]{1,4})?", RegexOptions.Compiled);
        private static readonly Regex cptRe = new(@"\b\d{5}\b", RegexOptions.Compiled);
        private static readonly Regex admitRe = new(@"入院[:：]?\s*(?<d>\d{4}[/-]\d{1,2}[/-]\d{1,2})", RegexOptions.Compiled);
        private static readonly Regex dischargeRe = new(@"出院[:：]?\s*(?<d>\d{4}[/-]\d{1,2}[/-]\d{1,2})", RegexOptions.Compiled);
        private static readonly Regex injRe = new(@"(車禍|交通事故|撞擊|跌倒|扭傷|工傷|運動傷害|機車自摔)", RegexOptions.Compiled);
        private static readonly Regex pregYesRe = new(@"(懷孕|妊娠|孕\d{1,2}週)", RegexOptions.Compiled);
        private static readonly Regex pregNoRe = new(@"(未懷孕|否認懷孕)", RegexOptions.Compiled);
        private static readonly Regex pastRe = new(@"既往(?:病)?史[:：]\s*([^\n\r]+)", RegexOptions.Compiled);
        private static readonly Regex feeRe = new(@"(?<item>住院醫療費用|手術費用|掛號費|藥費|自付額)[：:]\s*(?:NT\$|新臺?台幣|元)?\s*(?<amt>[\d,]+)", RegexOptions.Compiled);

        // ====== 藥名抽取 Regex（Lazy + Fallback）======
        // 首選：CJK Unicode 區塊名（若環境不支援，會丟 ArgumentException）
        private const string MedPatternPrimary =
            @"(?<drug>[\p{IsCJKUnifiedIdeographs}\p{IsCJKCompatibilityIdeographs}A-Za-z][\p{IsCJKUnifiedIdeographs}\p{IsCJKCompatibilityIdeographs}A-Za-z\- ]+?)\s+" +
            @"(?<dose>\d+(?:\.\d+)?)" +
            @"(?<unit>mg|g|ml|毫克|公克|毫升|錠|粒)\s*" +
            @"(?<route>PO|IV|IM|SC|口服|靜脈|皮下注)?\s*" +
            @"(?<freq>qd|bid|tid|qid|q\d+h|每日\d次)?";

        // 回退：明確 Unicode 範圍（最穩）
        // \u3400-\u4DBF (Ext A), \u4E00-\u9FFF (CJK), \uF900-\uFAFF (Compat Ideographs), \u3007 (〇)
        private const string HanRanges = @"\u3400-\u4DBF\u4E00-\u9FFF\uF900-\uFAFF\u3007";
        private static readonly string MedPatternFallback =
            $@"(?<drug>[{HanRanges}A-Za-z][{HanRanges}A-Za-z\- ]+?)\s+" +
            @"(?<dose>\d+(?:\.\d+)?)" +
            @"(?<unit>mg|g|ml|毫克|公克|毫升|錠|粒)\s*" +
            @"(?<route>PO|IV|IM|SC|口服|靜脈|皮下注)?\s*" +
            @"(?<freq>qd|bid|tid|qid|q\d+h|每日\d次)?";

        private static readonly Lazy<Regex> medReLazy = new(() =>
        {
            try
            {
                return new Regex(
                    MedPatternPrimary,
                    RegexOptions.Compiled |
                    RegexOptions.IgnoreCase |
                    RegexOptions.CultureInvariant
                );
            }
            catch (ArgumentException)
            {
                // 碰到 Unknown property（在部分 Unity/Mono 版本）時，改用範圍版
                return new Regex(
                    MedPatternFallback,
                    RegexOptions.Compiled |
                    RegexOptions.IgnoreCase |
                    RegexOptions.CultureInvariant
                );
            }
        });

        private static Regex MedRe => medReLazy.Value;

        // ==== 封裝：從 PDF 路徑抽取 ====
        public static ExtractionDocument ExtractToDocument(string pdfPath, string caseId = null)
        {
            var text = PdfToText(pdfPath);
            return ExtractFromText(text, caseId ?? Path.GetFileNameWithoutExtension(pdfPath));
        }

        // ==== 核心：從文字抽取 ====
        public static ExtractionDocument ExtractFromText(string rawText, string caseId)
        {
            var text = PreprocessText(rawText);

            // (1) 就醫型態（簡化比對）
            string encType = text.Contains("住院") ? "住院" :
                             text.Contains("急診") ? "急診" :
                             text.Contains("門診") ? "門診" : "未知";

            // (2) 入出院日期
            DateTime? admit = null, discharge = null;
            int? los = null;

            var admitM = admitRe.Match(text);
            if (admitM.Success && DateTime.TryParse(admitM.Groups["d"].Value.Replace('/', '-'), CultureInfo.InvariantCulture, DateTimeStyles.None, out var adt))
                admit = adt;

            var disM = dischargeRe.Match(text);
            if (disM.Success && DateTime.TryParse(disM.Groups["d"].Value.Replace('/', '-'), CultureInfo.InvariantCulture, DateTimeStyles.None, out var ddt))
                discharge = ddt;

            if (admit != null && discharge != null)
                los = (int)(discharge.Value.Date - admit.Value.Date).TotalDays;

            // (3) 組裝 facts
            var facts = new Facts();

            // 診斷 (ICD-10-CM)
            foreach (Match m in icdRe.Matches(text))
            {
                facts.diagnoses.Add(new Diagnosis
                {
                    text = m.Value,
                    code_system = "ICD-10-CM",
                    code = m.Value,
                    evidence = new Evidence { start = m.Index, end = m.Index + m.Length, snippet = Snip(text, m.Index, m.Index + m.Length) }
                });
            }

            // 處置/手術 (CPT)
            foreach (Match m in cptRe.Matches(text))
            {
                facts.procedures.Add(new Procedure
                {
                    text = "Procedure",
                    code_system = "CPT",
                    code = m.Value,
                    date = null,
                    evidence = new Evidence { start = m.Index, end = m.Index + m.Length, snippet = Snip(text, m.Index, m.Index + m.Length) }
                });
            }

            // 受傷原因
            var im = injRe.Match(text);
            if (im.Success)
            {
                facts.injury_cause = new InjuryCause
                {
                    category = (im.Value == "車禍" || im.Value == "交通事故") ? "交通事故" : "意外",
                    detail = im.Value,
                    evidence = new Evidence { start = im.Index, end = im.Index + im.Length, snippet = Snip(text, im.Index, im.Index + im.Length) }
                };
            }

            // 就醫型態段證據
            Evidence encEv;
            if (admitM.Success) encEv = new Evidence { start = admitM.Index, end = admitM.Index + admitM.Length, snippet = Snip(text, admitM.Index, admitM.Index + admitM.Length) };
            else if (disM.Success) encEv = new Evidence { start = disM.Index, end = disM.Index + disM.Length, snippet = Snip(text, disM.Index, disM.Index + disM.Length) };
            else encEv = new Evidence { start = 0, end = Math.Min(text.Length, 1), snippet = Snip(text, 0, Math.Min(1, text.Length)) };

            facts.encounter_type = (admit != null || discharge != null || encType != "未知")
                ? new EncounterType
                {
                    type = encType,
                    admit_date = admit?.ToString("yyyy-MM-dd"),
                    discharge_date = discharge?.ToString("yyyy-MM-dd"),
                    length_of_stay_days = los,
                    evidence = encEv
                }
                : null;

            // 懷孕
            facts.pregnant = pregNoRe.IsMatch(text) ? false :
                             (pregYesRe.IsMatch(text) ? true : (bool?)null);

            // 既往病史
            foreach (Match m in pastRe.Matches(text))
            {
                var span = m.Groups[1];
                facts.past_history.Add(new PastHistoryItem
                {
                    text = span.Value.Trim(),
                    evidence = new Evidence { start = span.Index, end = span.Index + span.Length, snippet = Snip(text, span.Index, span.Index + span.Length) }
                });
            }

            // 用藥
            foreach (Match m in MedRe.Matches(text))
            {
                double? dv = double.TryParse(m.Groups["dose"].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : null;

                facts.medications.Add(new Medication
                {
                    name = m.Groups["drug"].Value.Trim(),
                    dose = new Medication.Dose { value = dv, unit = m.Groups["unit"].Value },
                    route = string.IsNullOrWhiteSpace(m.Groups["route"].Value) ? null : m.Groups["route"].Value.ToUpperInvariant(),
                    frequency = string.IsNullOrWhiteSpace(m.Groups["freq"].Value) ? null : m.Groups["freq"].Value.ToUpperInvariant(),
                    evidence = new Evidence { start = m.Index, end = m.Index + m.Length, snippet = Snip(text, m.Index, m.Index + m.Length) }
                });
            }

            // 費用
            foreach (Match m in feeRe.Matches(text))
            {
                int amt = int.TryParse(m.Groups["amt"].Value.Replace(",", ""), NumberStyles.Integer, CultureInfo.InvariantCulture, out var a) ? a : 0;
                facts.charges.Add(new Charge
                {
                    item = m.Groups["item"].Value,
                    amount_ntd = amt,
                    evidence = new Evidence { start = m.Index, end = m.Index + m.Length, snippet = Snip(text, m.Index, m.Index + m.Length) }
                });
            }

            // 組最終文件
            return new ExtractionDocument
            {
                case_id = caseId,
                facts = facts,
                raw_offsets_encoding = "UTF-16"
            };
        }

        // 寫檔工具：輸出 .json（UTF-8 BOM 無）
        public static void SaveJson(ExtractionDocument doc, string outputPath)
        {
            var json = JsonConvert.SerializeObject(doc, Formatting.Indented);
            File.WriteAllText(outputPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        }

        // 寫檔工具：輸出 .txt（原文）
        public static void SaveText(string text, string outputPath)
        {
            File.WriteAllText(outputPath, text, new UTF8Encoding(false));
        }
    }
}
