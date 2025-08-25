using System.IO;
using UnityEngine;
using UnityEngine.UI;

using MedIE;

public class MedIEManager : MonoBehaviour
{
    [SerializeField] private Button pickFileBtn;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        pickFileBtn.onClick.AddListener(() => 
        {
            string path = TextReaderUtil.PickFileByDialog();
            if (!string.IsNullOrEmpty(path))
            {
                string rawText = TextReaderUtil.ReadTextFile(path);
                string llmJson = MedicalLlmFormatter.ToLlmJson(rawText);
                Debug.Log(llmJson);
            }
        });
    }

    // Update is called once per frame
    void Update()
    {
        
    }
}
