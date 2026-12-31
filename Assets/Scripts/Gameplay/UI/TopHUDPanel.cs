using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 根据比赛状态刷新顶部计分、计时文本，并在结束时打开结算面板
/// </summary>
public class TopHUDPanel : MonoBehaviour
{
    public Text txtP1Score;
    public Text txtP2Score;
    public Text txtTimer;

    public ResultPanel resultPanel;
    public NetworkRoom networkRoom;

    private bool _resultShown;
    private uint _lastMatchId;
    private bool _hasMatchId;

    // HUD 只读取比赛状态，不负责修改比赛规则
    private void Update()
    {
        uint matchId = networkRoom.MatchId;
        if (!_hasMatchId || matchId != _lastMatchId)
        {
            _hasMatchId = true;
            _lastMatchId = matchId;
            _resultShown = false;
            resultPanel.gameObject.SetActive(false);
        }

        MatchPhase phase = networkRoom.MatchPhase;
        bool isFinished = phase == MatchPhase.Finished;

        txtP1Score.gameObject.SetActive(!isFinished);
        txtP2Score.gameObject.SetActive(!isFinished);
        txtTimer.gameObject.SetActive(!isFinished);

        if (isFinished)
        {
            if (!_resultShown)
            {
                int winnerScore = networkRoom.Winner == PlayerSlot.Player1
                    ? networkRoom.Player1Score
                    : networkRoom.Player2Score;
                resultPanel.Show(networkRoom.Winner, winnerScore.ToString());
                _resultShown = true;
            }

            return;
        }

        _resultShown = false;
        resultPanel.gameObject.SetActive(false);

        txtP1Score.text = "Player1 : " + networkRoom.Player1Score;
        txtP2Score.text = "Player2 : " + networkRoom.Player2Score;
        txtTimer.text = phase == MatchPhase.SuddenDeath && networkRoom.CanMove
            ? "Sudden Death!"
            : networkRoom.RemainingSeconds.ToString();
    }
}