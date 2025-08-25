using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Unity.VisualScripting;
using UnityEngine;

[Serializable]
public class RagChunk
{
    public string id;           // 唯一識別（可選）
    public string source;       // 檔名（不含路徑）
    public string relPath;      // 檔案路徑（可選，之後可改為相對路徑）
    public int chunkIndex;      // 該檔案內第幾個 chunk
    public string text;         // 片段內容
    public List<float> emb;     // 向量
    public long createdAtUnix;  // 建立時間（UTC Unix 秒）
}


[Serializable]
public class RagIndexData
{
    public List<RagChunk> chunks = new();
}
public static class RagIndex
{
    public static List<string> ChunkText(string text, int size, int overlap)
    {
        var list = new List<string>();
        
        if (string.IsNullOrEmpty(text))
        {
            return list;
        }

        int start = 0;

        while (start < text.Length)
        {
            int end     = Math.Min(text.Length, start + size);
            var chunk   = text.Substring(start, end - start);
            list.Add(chunk);

            if (end == text.Length)
            {
                break;
            }
            
            start       = Math.Max(end - overlap, start + 1);
        }
        return list;
    }


    // 依 token 估算分段（不需真正 tokenizer），以語系估算每 token 可容納的字元數
    public static List<string> ChunkTextByEstimatedTokens(
    string text,
    int maxTokens,
    int overlapTokens,
    float latinCharsPerToken = 4f,
    float cjkCharsPerToken = 1.6f)
    {
        var chunks = new List<string>();
        if (string.IsNullOrEmpty(text) || maxTokens <= 0) return chunks;


        int start = 0;
        while (start < text.Length)
        {
            int i = start;
            float tokenCount = 0f;
            int lastSafeBreak = start; // 優先在換行/句點等處切
            while (i < text.Length)
            {
                char ch = text[i];
                float charsPerToken = IsCJK(ch) ? cjkCharsPerToken : latinCharsPerToken;
                tokenCount += 1f / Mathf.Max(0.5f, charsPerToken); // 防止除以太小


                // 紀錄較好的斷點（換行、句號、空白、逗號等）
                if (ch == '\n' || ch == '\r' || ch == ' ' || ch == '，' || ch == '。' || ch == ',' || ch == '.')
                    lastSafeBreak = i + 1;

                if (tokenCount >= maxTokens)
                {
                    int end = lastSafeBreak > start ? lastSafeBreak : i + 1;
                    chunks.Add(text.Substring(start, end - start));


                    // 以平均 chars/token 估算重疊的字元數
                    float avgCharsPerToken = (end - start) / Mathf.Max(1f, tokenCount);
                    int overlapChars = Mathf.Clamp(Mathf.RoundToInt(overlapTokens * avgCharsPerToken), 0, end - start);

                    start = Math.Max(end - overlapChars, start + 1);
                    break;
                }
                i++;
            }


            if (i >= text.Length)
            {
                // 收尾
                chunks.Add(text.Substring(start));
                break;
            }
        }
        return chunks;
    }


    // 判斷是否為 CJK 字元（粗略）
    public static bool IsCJK(char c)
    {
        return (c >= '一' && c <= '鿿') // CJK Unified Ideographs
        || (c >= '㐀' && c <= '䶿') // Extension A
        || (c >= '぀' && c <= 'ヿ') // Hiragana/Katakana
        || (c >= '가' && c <= '힯') // Hangul Syllables
        || (c >= 'ｦ' && c <= 'ﾟ'); // Halfwidth Katakana
    }


    public static double CosineSimilarity(IList<float> a, IList<float> b)
    {
        if (a.Count != b.Count)
        {
            throw new ArgumentException("向量維度不一致");
        }

        double dot = 0, na = 0, nb = 0;
        
        for (int i = 0; i < a.Count; i++) 
        { 
            dot += a[i] * b[i]; 
            na  += a[i] * a[i]; 
            nb  += b[i] * b[i]; 
        }

        return dot / (Math.Sqrt(na) * Math.Sqrt(nb) + 1e-8);
    }


    public static string IndexPath => Path.Combine(Application.persistentDataPath, "rag_index.json");


    public static void Save(RagIndexData data)
    {
        var json = JsonUtility.ToJson(data);
        File.WriteAllText(IndexPath, json, Encoding.UTF8);
    }


    public static RagIndexData Load()
    {
        if (!File.Exists(IndexPath))
        {
            return new RagIndexData();
        }

        var json = File.ReadAllText(IndexPath, Encoding.UTF8);
        return JsonUtility.FromJson<RagIndexData>(json) ?? new RagIndexData();
    }
}