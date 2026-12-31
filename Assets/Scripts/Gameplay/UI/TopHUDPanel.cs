using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 根据比赛状态刷新顶部计分、计时文本，并在结束时打开结算面板
/// </summary>
public class TopHUDPanel : MonoBehaviour
{
    [SerializeField] private Text txtP1Score;
    [SerializeField] private Text txtP2Score;
    [SerializeField] private Text txtTimer;

    [SerializeField] private ResultPanel resultPanel;
    [SerializeField] private NetworkRoom networkRoom;

    private bool? _finished;
    private int _lastP1 = -1;
    private int _lastP2 = -1;
    private int _lastSeconds = int.MinValue;

    private void Update()
    {
        bool finished = networkRoom.MatchPhase == MatchPhase.Finished;
        if (_finished != finished)
        {
            _finished = finished;
            txtP1Score.gameObject.SetActive(!finished);
            txtP2Score.gameObject.SetActive(!finished);
            txtTimer.gameObject.SetActive(!finished);
            if (finished)
                resultPanel.Show(networkRoom.Winner, networkRoom.Player1Score, networkRoom.Player2Score);
            else
                resultPanel.gameObject.SetActive(false);
        }

        if (finished)
            return;

        if (_lastP1 != networkRoom.Player1Score)
        {
            _lastP1 = networkRoom.Player1Score;
            txtP1Score.text = $"Player1 : {_lastP1}";
        }

        if (_lastP2 != networkRoom.Player2Score)
        {
            _lastP2 = networkRoom.Player2Score;
            txtP2Score.text = $"Player2 : {_lastP2}";
        }

        bool suddenDeath = networkRoom.MatchPhase == MatchPhase.SuddenDeath && networkRoom.CanMove;
        int seconds = suddenDeath ? -1 : networkRoom.RemainingSeconds;
        if (_lastSeconds != seconds)
        {
            _lastSeconds = seconds;
            txtTimer.text = suddenDeath ? "Sudden Death!" : seconds.ToString();
        }
    }
}
