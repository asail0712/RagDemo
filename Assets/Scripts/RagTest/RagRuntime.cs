using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

#if UNITY_EDITOR
using UnityEditor;
#endif

public class RagRuntime : MonoBehaviour
{
    [SerializeField] private RAGConfig config;

    [TextArea(2, 4)] public string question;
    [TextArea(10, 20)] public string answerWithRag;
    [TextArea(10, 20)] public string answer;

    private RagIndexData _index;


    void Awake()
    {
        if (config == null)
        {
            Debug.LogError("RAGConfig 未指定");
        }

        _index = RagIndex.Load();
        
        Debug.Log($"RAG 索引載入：{_index.chunks.Count} chunks | {RagIndex.IndexPath}");
    }


    [ContextMenu("Index StreamingAssets/data")]
    public async void Index()
    {
        try
        {
            var folder = Path.Combine(Application.streamingAssetsPath, "data");
            if (!Directory.Exists(folder))
            {
                Debug.LogWarning($"資料夾不存在：{folder}");
                return;
            }

            var files   = Directory.GetFiles(folder, "*.txt", SearchOption.AllDirectories);
            var newData = new RagIndexData();

            foreach (var path in files)
            {
                var txt     = File.ReadAllText(path, Encoding.UTF8);
                var chunks  = RagIndex.ChunkText(txt, config.chunkChars, config.chunkOverlap);
                var list    = new List<RagChunk>(chunks.Count);
                var nowUnix = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
                for (int i = 0; i < chunks.Count; i++)
                {
                    list.Add(new RagChunk
                    {
                        id              = Guid.NewGuid().ToString("N"),
                        source          = Path.GetFileName(path),
                        relPath         = path,
                        chunkIndex      = i,
                        text            = chunks[i],
                        createdAtUnix   = nowUnix
                    });
                }

                // 批次產生向量
                var embeddings = await OpenAIClient.CreateEmbeddingsAsync(config.openAI_API_Key, config.embeddingModel, list.Select(x => x.text).ToList());
                for (int i = 0; i < list.Count; i++)
                {
                    list[i].emb = embeddings[i];
                }

                newData.chunks.AddRange(list);
                Debug.Log($"索引：{Path.GetFileName(path)} → {list.Count} chunks");
            }


            RagIndex.Save(newData);
            _index = newData;

            Debug.Log($"完成索引：{_index.chunks.Count} chunks 儲存於 {RagIndex.IndexPath}");
        }
        catch (Exception ex)
        {
            Debug.LogError(ex);
        }
    }


    [ContextMenu("Ask Now")]
    public async void Ask(Action<string> finishAction)
    {
        if (string.IsNullOrWhiteSpace(question)) 
        { 
            Debug.LogWarning("請先輸入問題"); return; 
        }

        if (_index == null || _index.chunks.Count == 0) 
        { 
            Debug.LogWarning("請先 Index() 建立索引"); return; 
        }

        try
        {
            var qEmb    = (await OpenAIClient.CreateEmbeddingsAsync(config.openAI_API_Key, config.embeddingModel, new List<string> { question }))[0];

            var top     = _index.chunks
            .Select(c => new { c, score = RagIndex.CosineSimilarity(qEmb, c.emb) })
            .OrderByDescending(x => x.score)
            .Take(config.topK)
            .Select(x => x.c)
            .ToList();

            var context             = string.Join("\n---\n", top.Select(c => $"來源: {c.source}\n內容: {c.text}"));
            var promptWithoutRag    = $@"你是企業內部知識庫助理。請回答問題；不確定就直說不知道：
                                        【問題】\n{question}\n\n";
            var promptWithRag       = $@"你是企業內部知識庫助理。請僅使用下方『已檢索片段』回答問題；不確定就直說不知道：
                                        【問題】\n{question}\n\n【已檢索片段】\n{context}";


            answer = await OpenAIClient.ChatAsync(
                config.openAI_API_Key,
                config.chatModel,
                systemPrompt: "你是嚴謹的企業助理，回答必據實，不足則明說。",
                userPrompt: promptWithoutRag
            );

            answerWithRag = await OpenAIClient.ChatAsync(
                config.openAI_API_Key,
                config.chatModel,
                systemPrompt: "你是嚴謹的企業助理，回答必據實，不足則明說。",
                userPrompt: promptWithRag
            );

            finishAction?.Invoke(answerWithRag);
        }
        catch (Exception ex)
        {
            Debug.LogError(ex);
        }
    }
}