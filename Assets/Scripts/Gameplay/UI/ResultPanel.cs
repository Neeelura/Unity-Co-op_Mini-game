using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 显示比赛胜者和最终分数，并处理重新开始按钮
/// </summary>
public class ResultPanel : MonoBehaviour
{
    public Text txtWinner;
    public Text txtScore;
    public Button btnRestart;

    public MatchController matchController;

    private void Awake()
    {
        btnRestart.onClick.AddListener(() =>
        {
            gameObject.SetActive(false);
            matchController.EnterMatch();
        });
    }

    public void Show(PlayerSlot winner, string score)
    {
        txtWinner.text = winner == PlayerSlot.Player1 ? "Player 1 Wins!" : "Player 2 Wins!";
        txtScore.text = "Score: " + score;
        gameObject.SetActive(true);
    }
}