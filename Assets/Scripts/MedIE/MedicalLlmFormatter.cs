// MedicalLlmFormatter.cs
// 單層、用完即丟：把病歷原文 → 清洗/抽取 → 輸出 LLM 用 JSON（不存檔）
// 相依：Newtonsoft.Json（Unity 內建套件 com.unity.nuget.newtonsoft-json）
// 相容：.NET Standard 2.0（Unity 2020+ 都可）

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Newtonsoft.Json;

namespace MedIE
{
    public static class MedicalLlmFormatter
    {
        /// <summary>
        /// 將病歷原文轉為單層 JSON（給 LLM 用）。不落地、不快取。
        /// </summary>
        public static string ToLlmJson(string rawMedicalText, int fulltextPreviewMaxChars = 2000)
        {
            string norm = Normalize(rawMedicalText ?? string.Empty);

            // 1) 基本抽取
            var encounterTypes = ExtractEncounterTypes(norm);                      // ["inpatient","er","icu","outpatient","day_surgery"]
            var (admit, discharge) = ExtractAdmitDischargeDates(norm);                // 支援民國/西元
            int? los = CalcLengthOfStayDays(admit, discharge);

            bool? hadSurgery = DetectSurgery(norm);
            DateTime? surgeryDate = ExtractSurgeryDate(norm);
            string surgeryText = ExtractSurgeryText(norm);

            var surgeryCodes = ExtractCodes(norm, "PCS|CPT");                   // 手術/處置碼
            var diagnosisCodes = ExtractCodes(norm, "ICD-10|ICD-10-CM|ICD10|ICD-9|ICD9");

            int? icuDays = ExtractIcuDays(norm);

            bool? isTrafficAccident = DetectTrafficAccident(norm);
            DateTime? accidentDate = ExtractAccidentDate(norm);

            long? expense = ExtractExpenseAmount(norm);

            string primaryDxText = ExtractPrimaryDiagnosisText(norm);

            // 2) snippets（單層欄位，方便 LLM 交叉核對）
            string snippetEncounter = SnipFirst(norm, EncounterKeywordsPattern, 160);
            string snippetSurgery = SnipFirst(norm, SurgeryKeywordsPattern, 160);
            string snippetIcu = SnipFirst(norm, IcuKeywordsPattern, 160);
            string snippetAccident = SnipFirst(norm, AccidentKeywordsPattern, 160);
            string snippetExpense = SnipFirst(norm, ExpensePattern, 160);
            string snippetDx = SnipFirst(norm, DiagnosisKeywordsPattern, 160);

            // 3) 組單層 payload
            var payload = new Dictionary<string, object>
            {
                ["case_text_sha256"] = Sha256(norm),

                ["encounter_types"] = encounterTypes,
                ["admit_date"] = ToIsoDate(admit),
                ["discharge_date"] = ToIsoDate(discharge),
                ["length_of_stay_days"] = los,

                ["had_surgery"] = hadSurgery,
                ["surgery_date"] = ToIsoDate(surgeryDate),
                ["surgery_text"] = surgeryText,                 // 例：左側人工髖關節置換手術 (Total Hip Replacement)
                ["surgery_codes"] = surgeryCodes,

                ["primary_diagnosis_text"] = primaryDxText,
                ["diagnosis_codes"] = diagnosisCodes,

                ["icu_days"] = icuDays,

                ["is_traffic_accident"] = isTrafficAccident,
                ["accident_date"] = ToIsoDate(accidentDate),

                ["medical_expense_amount"] = expense,                     // NTD

                ["snippet_encounter"] = snippetEncounter,
                ["snippet_surgery"] = snippetSurgery,
                ["snippet_icu"] = snippetIcu,
                ["snippet_accident"] = snippetAccident,
                ["snippet_expense"] = snippetExpense,
                ["snippet_diagnosis"] = snippetDx,

                ["fulltext_preview"] = SafePreview(norm, fulltextPreviewMaxChars)
            };

            // 可選：若沒有入出院日期但抓到手術日期，標記為 surgery_only
            if (payload["admit_date"] == null && payload["discharge_date"] == null && surgeryDate.HasValue)
                payload["surgery_only"] = true;

            // 4) 輸出緊湊 JSON（單層）
            return JsonConvert.SerializeObject(payload, Formatting.None);
        }

        // ========================= 規則與工具 =========================

        /// <summary>清洗：空白/換行/半形數字等。</summary>
        static string Normalize(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;

            var t = s.Replace('\u00A0', ' ') // non-breaking space
                     .Replace("\r\n", "\n")
                     .Replace("\r", "\n");

            // 合併多重空白與多重換行
            t = Regex.Replace(t, @"[ \t]{2,}", " ");
            t = Regex.Replace(t, @"\n{3,}", "\n\n");

            // 全形數字轉半形
            t = ToHalfWidthDigits(t);

            return t.Trim();
        }

        static string ToHalfWidthDigits(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var map = new Dictionary<char, char>
            {
                ['０'] = '0',
                ['１'] = '1',
                ['２'] = '2',
                ['３'] = '3',
                ['４'] = '4',
                ['５'] = '5',
                ['６'] = '6',
                ['７'] = '7',
                ['８'] = '8',
                ['９'] = '9'
            };
            var sb = new StringBuilder(s.Length);
            foreach (var c in s) sb.Append(map.TryGetValue(c, out var d) ? d : c);
            return sb.ToString();
        }

        static string ToIsoDate(DateTime? dt) => dt.HasValue ? dt.Value.ToString("yyyy-MM-dd") : null;

        static string Sha256(string s)
        {
            using (var sha = SHA256.Create())
            {
                var hash = sha.ComputeHash(Encoding.UTF8.GetBytes(s));
                var sb = new StringBuilder(hash.Length * 2);
                foreach (var b in hash) sb.Append(b.ToString("x2"));
                return sb.ToString();
            }
        }

        // -------- Encounter 類型 --------
        // 回傳枚舉限定值：inpatient/outpatient/er/icu/day_surgery
        static readonly Regex EncounterKeywordsPattern = new Regex(
            @"住院|出院|門診(?!手術)|急診|急救|加護病房|ICU|日間手術|日間(?:醫療|治療)|門急診|病房",
            RegexOptions.Compiled);

        static List<string> ExtractEncounterTypes(string text)
        {
            var set = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (Regex.IsMatch(text, @"住院|病房|出院小結")) set.Add("inpatient");
            if (Regex.IsMatch(text, @"門診(?!手術)|回診|門診醫囑")) set.Add("outpatient");
            if (Regex.IsMatch(text, @"急診|急救|急診留觀")) set.Add("er");
            if (Regex.IsMatch(text, @"ICU|加護病房|加護病室|重症監護")) set.Add("icu");
            if (Regex.IsMatch(text, @"日間手術|日間(?:醫療|治療)")) set.Add("day_surgery");
            return set.ToList();
        }

        // -------- 入出院日期（支援民國/西元）--------
        static readonly Regex DatePatternWest = new Regex(
            @"(20\d{2}|19\d{2})[-./年](\d{1,2})[-./月](\d{1,2})日?",
            RegexOptions.Compiled);

        static readonly Regex DatePatternROC = new Regex(
            @"民國\s*(\d{2,3})[年/.\-](\d{1,2})[月/.\-](\d{1,2})日?",
            RegexOptions.Compiled);

        static (DateTime? admit, DateTime? discharge) ExtractAdmitDischargeDates(string text)
        {
            DateTime? admit = null, discharge = null;

            // 直接語義抓取
            var admitMatch = Regex.Match(text, @"(入院|住院|收治|入住)[^\n]{0,12}?(" + DatePatternROC + @"|" + DatePatternWest + @")");
            if (admitMatch.Success) admit = ToDate(admitMatch.Value);

            var dischargeMatch = Regex.Match(text, @"(出院|轉出|出院日期)[^\n]{0,12}?(" + DatePatternROC + @"|" + DatePatternWest + @")");
            if (dischargeMatch.Success) discharge = ToDate(dischargeMatch.Value);

            // 後備：若只抓到一般日期序列，取最早/最晚（僅在未抓到語義日期時）
            if (!admit.HasValue || !discharge.HasValue)
            {
                var all = new List<DateTime>();
                foreach (Match m in DatePatternROC.Matches(text))
                {
                    var dt = ToDate(m.Value);
                    if (dt.HasValue) all.Add(dt.Value);
                }
                foreach (Match m in DatePatternWest.Matches(text))
                {
                    var dt = ToDate(m.Value);
                    if (dt.HasValue) all.Add(dt.Value);
                }

                if (all.Count >= 2)
                {
                    all.Sort();
                    if (!admit.HasValue) admit = all.First();
                    if (!discharge.HasValue) discharge = all.Last();
                }
            }
            return (admit, discharge);
        }

        static DateTime? ToDate(string s)
        {
            // 民國
            var roc = DatePatternROC.Match(s);
            if (roc.Success)
            {
                int ry = SafeInt(roc.Groups[1].Value);
                int y = ry + 1911;
                int m = SafeInt(roc.Groups[2].Value);
                int d = SafeInt(roc.Groups[3].Value);
                return SafeDate(y, m, d);
            }

            // 西元
            var west = DatePatternWest.Match(s.Replace("年", "-").Replace("月", "-").Replace("日", ""));
            if (west.Success)
            {
                int y = SafeInt(west.Groups[1].Value);
                int m = SafeInt(west.Groups[2].Value);
                int d = SafeInt(west.Groups[3].Value);
                return SafeDate(y, m, d);
            }

            return null;
        }

        static int SafeInt(string s)
        {
            int v; return int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out v) ? v : 0;
        }

        static DateTime? SafeDate(int y, int m, int d)
        {
            try { return new DateTime(y, m, d); } catch { return null; }
        }

        static int? CalcLengthOfStayDays(DateTime? admit, DateTime? discharge)
        {
            if (admit.HasValue && discharge.HasValue && discharge.Value >= admit.Value)
            {
                int days = (int)(discharge.Value - admit.Value).TotalDays + 1; // 含首尾日
                return Math.Max(days, 1);
            }
            return null;
        }

        // -------- 手術/ICU/事故 --------
        static readonly Regex SurgeryKeywordsPattern = new Regex(
            @"手術|開刀|術式|麻醉|術後|腹腔鏡|縫合|切除|置放|修補|骨折固定|鋼板|內視鏡|生檢|止血術|置換|關節置換|髖關節置換|THR|Total Hip Replacement",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        static bool? DetectSurgery(string text)
        {
            bool yes = SurgeryKeywordsPattern.IsMatch(text);
            bool no = Regex.IsMatch(text, @"無手術|未手術|未開刀|未行手術");
            if (yes && !no) return true;
            if (!yes && no) return false;
            return yes ? (bool?)true : null;
        }

        static DateTime? ExtractSurgeryDate(string text)
        {
            // 例：「已於民國114年07月29日接受」「手術日期：民國114年…」「2025-07-29 進行手術」
            var m = Regex.Match(text, @"(手術|開刀|術式|接受)[^\n]{0,12}?((民國\s*\d{2,3}[年/.\-]\d{1,2}[月/.\-]\d{1,2}日?)|(\d{4}[./-]\d{1,2}[./-]\d{1,2}))",
                                RegexOptions.IgnoreCase);
            return m.Success ? ToDate(m.Value) : null;
        }

        static string ExtractSurgeryText(string text)
        {
            // 常見關鍵：人工髖關節置換 / Total Hip Replacement / THR
            var m = Regex.Match(text, @"(人工髖關節置換|髖關節置換|全髖置換|Total Hip Replacement|THR)", RegexOptions.IgnoreCase);
            return m.Success ? CleanInline(m.Value) : null;
        }

        static readonly Regex IcuKeywordsPattern = new Regex(
            @"ICU|加護病房|加護病室|重症監護",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        static int? ExtractIcuDays(string text)
        {
            // 例：「ICU 2日」「加護病房住院3天」
            var m = Regex.Match(text, @"(ICU|加護病房|加護病室)[^\n]{0,8}?(\d{1,3})\s*(日|天)", RegexOptions.IgnoreCase);
            if (m.Success && int.TryParse(m.Groups[2].Value, out int d)) return d;
            return null;
        }

        static readonly Regex AccidentKeywordsPattern = new Regex(
            @"交通事故|車禍|機車|自摔|擦撞|追撞|行車意外|道路事故|車輛事故",
            RegexOptions.Compiled);

        static bool? DetectTrafficAccident(string text)
        {
            if (AccidentKeywordsPattern.IsMatch(text)) return true;
            if (Regex.IsMatch(text, @"非交通事故|否認車禍|與交通事故無關")) return false;
            return null;
        }

        static DateTime? ExtractAccidentDate(string text)
        {
            var line = Regex.Match(text, @"(事故|車禍|意外)[^\n]{0,12}?((民國\s*\d{2,3}[年/.\-]\d{1,2}[月/.\-]\d{1,2}日?)|(\d{4}[./-]\d{1,2}[./-]\d{1,2}))",
                                   RegexOptions.IgnoreCase);
            return line.Success ? ToDate(line.Value) : null;
        }

        // -------- 金額／代碼 --------
        static readonly Regex ExpensePattern = new Regex(
            @"(NT\$|新台幣|新臺幣|台幣|TWD)\s?([\d,]{3,})",
            RegexOptions.Compiled);

        // 在檔案中靠近其他 Regex 定義處加上
        static readonly Regex DiagnosisKeywordsPattern = new Regex(
            @"診斷|病名|Impression|Assessment|Dx[:：]",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        static long? ExtractExpenseAmount(string text)
        {
            var m = ExpensePattern.Match(text);
            if (m.Success)
            {
                var num = m.Groups[2].Value.Replace(",", "");
                if (long.TryParse(num, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v))
                    return v;
            }
            return null;
        }

        static readonly Regex CodePatternGeneric = new Regex(
            // 捕捉「種類:代碼」或直接代碼：ICD-10-CM:S06.0、ICD10 S06.0、CPT 27130、ICD-10-PCS 0DTJ0ZZ
            @"\b((ICD-10-PCS|ICD-10-CM|ICD10|ICD-9|ICD9|CPT)\s*[:：]?\s*[\w\.\-]{3,10})\b",
            RegexOptions.Compiled | RegexOptions.IgnoreCase);

        static List<string> ExtractCodes(string text, string codeKindFilter)
        {
            var matches = CodePatternGeneric.Matches(text);
            var list = new List<string>();
            foreach (Match m in matches)
            {
                string kind = m.Groups[2].Value; // 類別字串
                if (Regex.IsMatch(kind, codeKindFilter, RegexOptions.IgnoreCase))
                {
                    list.Add(NormalizeCode(m.Groups[1].Value));
                }
            }
            return list
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            string NormalizeCode(string s) => Regex.Replace(s, @"\s+", "");
        }

        static string ExtractPrimaryDiagnosisText(string text)
        {
            // 嘗試抓「診斷：」「病名：」後的內容（擷取到換行）
            var m = Regex.Match(text, @"(診斷|病名)\s*[:：]\s*(.+)", RegexOptions.IgnoreCase);
            if (m.Success) return CleanInline(m.Groups[2].Value);
            // 後備：抓常見英文字段（Impression/Assessment/Dx）
            m = Regex.Match(text, @"(Impression|Assessment|Dx)\s*[:：]\s*(.+)", RegexOptions.IgnoreCase);
            if (m.Success) return CleanInline(m.Groups[2].Value);
            return null;
        }

        // -------- Snippet/Preview 工具 --------
        static string SnipFirst(string text, Regex pattern, int window)
        {
            var m = pattern.Match(text);
            if (!m.Success) return null;
            int idx = m.Index;
            int start = Math.Max(0, idx - window / 2);
            int end = Math.Min(text.Length, idx + m.Length + window / 2);
            var seg = text.Substring(start, end - start)
                          .Replace("\r", " ")
                          .Replace("\n", " ");
            return seg.Trim();
        }

        static string SafePreview(string text, int maxChars)
        {
            if (string.IsNullOrEmpty(text)) return text;
            return text.Length <= maxChars ? text : text.Substring(0, Math.Max(0, maxChars));
        }

        static string CleanInline(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            var t = s.Replace("\r", " ").Replace("\n", " ").Trim();
            t = Regex.Replace(t, @"\s{2,}", " ");
            return t;
        }
    }
}
