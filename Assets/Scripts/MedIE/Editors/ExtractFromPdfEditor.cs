using System.IO;
using UnityEditor;
using UnityEngine;

namespace MedIE.EditorTools
{
    public static class ExtractFromPdfEditor
    {
        [MenuItem("Tools/Medical IE/Extract from PDF...")]
        public static void ExtractFromPdf()
        {
            string pdf = EditorUtility.OpenFilePanel("Select medical PDF", "", "pdf");
            if (string.IsNullOrEmpty(pdf)) return;

            try
            {
                // 1) PDF → 純文字（帶頁界線）
                string text = PdfPigExtractor.PdfToText(pdf);

                // 2) 抽取 → Document
                string caseId = Path.GetFileNameWithoutExtension(pdf);
                var doc = PdfPigExtractor.ExtractFromText(text, caseId);

                // 3) 選輸出資料夾
                string root = Directory.GetParent(Application.dataPath)!.FullName;
                string outJson = Path.Combine(root, $"{caseId}.json");
                string outTxt = Path.Combine(root, $"{caseId}.txt");

                // 4) 存檔
                PdfPigExtractor.SaveJson(doc, outJson);
                PdfPigExtractor.SaveText(text, outTxt);

                // 5) 顯示預覽
                string preview = text;
                if (preview.Length > 800) preview = preview.Substring(0, 800) + "...";
                Debug.Log($"[MedIE] Exported:\nJSON: {outJson}\nTEXT: {outTxt}\n\nPreview:\n{preview}");
                EditorUtility.RevealInFinder(outJson);
            }
            catch (System.Exception ex)
            {
                Debug.LogError($"[MedIE] Failed: {ex.Message}");
            }
        }
    }
}
