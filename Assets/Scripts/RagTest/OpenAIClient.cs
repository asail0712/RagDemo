using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

[Serializable]
public class EmbeddingRequest
{
    // JsonUtility 不支援 object，多型會失敗；固定用 List<string>
    public List<string> input; // 單筆亦請包成長度 1 的 list
    public string model;
}

[Serializable]
public class EmbeddingData
{
    public List<float> embedding; // 向量
    public int index; // （可選）來源索引
}

[Serializable]
public class EmbeddingResponse
{
    public List<EmbeddingData> data;
}

[Serializable]
public class ChatMessage
{
    public string role; // "system" | "user" | "assistant"
    public string content; // 文字內容
}

[Serializable]
public class ChatRequest
{
    public string model; // 例如 gpt-4o-mini
    public List<ChatMessage> messages; // 對話訊息
    public float temperature = 0.2f; // 穩定為主
}

[Serializable]
public class ChatChoice
{
    public ChatMessage message; // 模型回覆
}

[Serializable]
public class ChatResponse
{
    public List<ChatChoice> choices; // 取第一個即可
}

public static class OpenAIClient
{
    const string EMB_URL    = "https://api.openai.com/v1/embeddings";
    const string CHAT_URL   = "https://api.openai.com/v1/chat/completions";


    public static async Task<List<List<float>>> CreateEmbeddingsAsync(string apiKey, string model, List<string> inputs)
    {
        var req             = new EmbeddingRequest { input = inputs, model = model };
        var json            = JsonUtility.ToJson(req);
        using var uwr       = new UnityWebRequest(EMB_URL, UnityWebRequest.kHttpVerbPOST);
        byte[] bodyRaw      = Encoding.UTF8.GetBytes(json);

        uwr.uploadHandler   = new UploadHandlerRaw(bodyRaw);
        uwr.downloadHandler = new DownloadHandlerBuffer();
        uwr.SetRequestHeader("Content-Type", "application/json");
        uwr.SetRequestHeader("Authorization", $"Bearer {apiKey}");

        var op = uwr.SendWebRequest();
        while (!op.isDone)
        {
            await Task.Yield();
        }

        if (uwr.result != UnityWebRequest.Result.Success)
        { 
            throw new Exception($"Embedding API 失敗: {uwr.responseCode} {uwr.error}\n{uwr.downloadHandler.text}");
        }

        var resp = JsonUtility.FromJson<EmbeddingResponse>(uwr.downloadHandler.text);
        var list = new List<List<float>>();
        
        foreach (var d in resp.data)
        {
            list.Add(d.embedding);
        }
        
        return list;
    }


    public static async Task<string> ChatAsync(string apiKey, string model, string systemPrompt, string userPrompt)
    {
        var req = new ChatRequest
        {
            model       = model,
            messages    = new List<ChatMessage>
            {
                new ChatMessage{ role = "system", content = systemPrompt },
                new ChatMessage{ role = "user", content = userPrompt }
            },
            temperature = 0.2f
        };
        var json = JsonUtility.ToJson(req);


        using var uwr       = new UnityWebRequest(CHAT_URL, UnityWebRequest.kHttpVerbPOST);
        byte[] bodyRaw      = Encoding.UTF8.GetBytes(json);
        uwr.uploadHandler   = new UploadHandlerRaw(bodyRaw);
        uwr.downloadHandler = new DownloadHandlerBuffer();

        uwr.SetRequestHeader("Content-Type", "application/json");
        uwr.SetRequestHeader("Authorization", $"Bearer {apiKey}");

        var op = uwr.SendWebRequest();
        while (!op.isDone) await Task.Yield();

        if (uwr.result != UnityWebRequest.Result.Success)
        {
            throw new Exception($"Chat API 失敗: {uwr.responseCode} {uwr.error}\n{uwr.downloadHandler.text}");
        }

        var resp = JsonUtility.FromJson<ChatResponse>(uwr.downloadHandler.text);
        return resp.choices != null && resp.choices.Count > 0 ? resp.choices[0].message.content : "(沒有回覆)";
    }
}