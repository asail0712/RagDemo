using UnityEngine;
using UnityEngine.UI;

public class RagManager : MonoBehaviour
{
    [SerializeField] private RagRuntime ragRuntime;
    [SerializeField] private Text displayTxt;
    [SerializeField] private InputField inputTxt;
    [SerializeField] private Button queryBtn;
    [SerializeField] private Button indexBtn;

    // Start is called once before the first execution of Update after the MonoBehaviour is created
    void Start()
    {
        inputTxt.text = ragRuntime.question;

        queryBtn.onClick.AddListener(() => 
        {
            ragRuntime.question = inputTxt.text;

            ragRuntime.Ask((resultStr) => 
            {
                displayTxt.text = resultStr;

                TextFileIO.SaveText(displayTxt.text);
            });
        });

        indexBtn.onClick.AddListener(() =>
        {
            ragRuntime.Index();
        });
    }
}
