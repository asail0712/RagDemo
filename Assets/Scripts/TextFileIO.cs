using System;
using System.IO;
using System.Text;
using UnityEngine;

public static class TextFileIO
{
    /// <summary>
    /// 儲存地點選項（行動平台一律會 fallback 到 PersistentData）
    /// </summary>
    public enum SaveLocation
    {
        PersistentData,   // Application.persistentDataPath（跨平台安全）
        Desktop,          // 桌面（僅 Standalone/Editor）
        Documents,        // 使用者文件夾（僅 Standalone/Editor）
        CustomDirectory   // 自訂絕對路徑（請提供 customDirectory）
    }

    /// <summary>
    /// 將文字存成 UTF-8 (無 BOM) 的 .txt 檔。
    /// 傳回最終完整路徑。
    /// </summary>
    public static string SaveText(
        string text,
        string fileName = "output.txt",
        SaveLocation location = SaveLocation.PersistentData,
        string customDirectory = null,
        bool append = false)
    {
        if (string.IsNullOrEmpty(fileName))
            fileName = "output.txt";

        // 取得基底資料夾
        string baseDir = GetBaseDirectory(location, customDirectory);

        // 保底：若目標資料夾為空或無效，退回 persistent
        if (string.IsNullOrWhiteSpace(baseDir))
            baseDir = Application.persistentDataPath;

        // 確保資料夾存在
        Directory.CreateDirectory(baseDir);

        // 組路徑（允許 fileName 含子資料夾：e.g., "Logs/run1/output.txt"）
        string fullPath = Path.Combine(baseDir, fileName);
        string dirOfFile = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(dirOfFile))
            Directory.CreateDirectory(dirOfFile);

        // UTF8 無 BOM
        var utf8NoBom = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false);

        try
        {
            if (append && File.Exists(fullPath))
                File.AppendAllText(fullPath, text, utf8NoBom);
            else
                File.WriteAllText(fullPath, text, utf8NoBom);

            Debug.Log($"[TextFileIO] Saved to: {fullPath}");
            return fullPath;
        }
        catch (Exception ex)
        {
            Debug.LogError($"[TextFileIO] Save failed: {ex.GetType().Name} - {ex.Message}\nPath: {fullPath}");
            throw;
        }
    }

    /// <summary>
    /// 從指定路徑讀取文字（UTF-8 為主）。
    /// </summary>
    public static string LoadText(string fullPath)
    {
        try
        {
            if (!File.Exists(fullPath))
                throw new FileNotFoundException("File not found", fullPath);

            return File.ReadAllText(fullPath, Encoding.UTF8);
        }
        catch (Exception ex)
        {
            Debug.LogError($"[TextFileIO] Load failed: {ex.GetType().Name} - {ex.Message}\nPath: {fullPath}");
            throw;
        }
    }

    /// <summary>
    /// 取得建議儲存路徑（不含檔名），可用於 UI 顯示。
    /// </summary>
    public static string GetSuggestedDirectory(SaveLocation location, string customDirectory = null)
    {
        return GetBaseDirectory(location, customDirectory);
    }

    private static string GetBaseDirectory(SaveLocation location, string customDirectory)
    {
        switch (location)
        {
            case SaveLocation.PersistentData:
                return Application.persistentDataPath;

            case SaveLocation.Desktop:
            case SaveLocation.Documents:
            case SaveLocation.CustomDirectory:
            default:
                {
                    // 在行動平台與 WebGL 上，限制較多，統一退回 persistent
#if UNITY_STANDALONE || UNITY_EDITOR
                    if (location == SaveLocation.Desktop)
                        return Environment.GetFolderPath(Environment.SpecialFolder.Desktop);
                    if (location == SaveLocation.Documents)
                        return Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                    if (location == SaveLocation.CustomDirectory)
                        return customDirectory; // 可能為 null，外層會保底

                    return Application.persistentDataPath;
#else
                return Application.persistentDataPath;
#endif
                }
        }
    }
}
