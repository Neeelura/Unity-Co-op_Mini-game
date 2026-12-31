using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 显示比赛胜者和最终分数，并处理重新开始按钮
/// </summary>
public class ResultPanel : MonoBehaviour
{
    [SerializeField] private Text txtWinner;
    [SerializeField] private Text txtScore;
    [SerializeField] private Button btnRestart;

    [SerializeField] private NetworkRoom networkRoom;

    private void Awake()
    {
        btnRestart.onClick.AddListener(networkRoom.RequestRestart);
    }

    public void Show(PlayerSlot winner, int player1Score, int player2Score)
    {
        txtWinner.text = winner == PlayerSlot.Player1 ? "Player 1 Wins!" : "Player 2 Wins!";
        txtScore.text = $"{player1Score} : {player2Score}";
        gameObject.SetActive(true);
    }
}