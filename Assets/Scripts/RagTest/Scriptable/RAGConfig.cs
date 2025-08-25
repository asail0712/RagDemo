using UnityEngine;


[CreateAssetMenu(menuName = "RAG/RAGConfig", fileName = "RAGConfig")]
public class RAGConfig : ScriptableObject
{
    [Header("OpenAI")]
    [Tooltip("測試用，正式環境建議不要把金鑰寫在資產裡。")]
    public string openAI_API_Key;


    [Tooltip("Embedding 模型，例如 text-embedding-3-small")]
    public string embeddingModel = "text-embedding-3-small";


    [Tooltip("Chat 模型，例如 gpt-4o-mini")]
    public string chatModel = "gpt-4o-mini";


    [Header("Chunking（字元為單位，示範用）")]
    [Tooltip("以字元數切段的長度（粗略）")]
    public int chunkChars = 800;
    [Tooltip("相鄰區塊的重疊字元數，避免語意被切斷")]
    public int chunkOverlap = 100;


    [Header("Chunking（token 估算，進階，可選）")]
    [Tooltip("勾選後改用 token 估算分段（較貼近成本/上限）")]
    public bool useTokenBasedChunking = false;
    [Tooltip("每個 chunk 目標最大 tokens（估算）")]
    public int maxTokensPerChunk = 400;
    [Tooltip("相鄰 chunk 重疊 tokens（估算）")]
    public int overlapTokens = 60;
    [Tooltip("英文/數字類字元：每個 token 約可容納的字元數（估算）")]
    public float tokenEstimateLatinCharsPerToken = 4f;
    [Tooltip("中日韓字元：每個 token 約可容納的字元數（估算）")]
    public float tokenEstimateCjkCharsPerToken = 1.6f;


    [Header("檢索設定")]
    public int topK = 5;
}