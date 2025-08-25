using System;
using System.IO;
using UnityEngine;

public static class TextReaderUtil
{
    /// <summary>
    /// 讀取外部文字檔案（UTF-8 編碼）。
    /// 注意：這裡是讀 OS 路徑，不是 StreamingAssets！
    /// </summary>
    /// <param name="filePath">完整路徑，例如 C:\data\case1.txt</param>
    /// <returns>檔案文字</returns>
    public static string ReadTextFile(string filePath)
    {
        try
        {
            if (!File.Exists(filePath))
            {
                Debug.LogError($"❌ 找不到檔案: {filePath}");
                return string.Empty;
            }

            // 預設用 UTF-8，如果有 BOM 也能自動處理
            string content = File.ReadAllText(filePath, System.Text.Encoding.UTF8);
            return content;
        }
        catch (Exception ex)
        {
            Debug.LogError($"讀取檔案失敗: {ex.Message}");
            return string.Empty;
        }
    }

    /// <summary>
    /// 讓使用者選檔（僅 Editor/Windows 可用）
    /// </summary>
#if UNITY_EDITOR || UNITY_STANDALONE_WIN
    public static string PickFileByDialog(string filter = "文字檔|*.txt")
    {
        string path = UnityEditor.EditorUtility.OpenFilePanel("選擇檔案", "", "txt");
        return string.IsNullOrEmpty(path) ? null : path;
    }
#endif
}
