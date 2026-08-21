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
    public MatchController matchController;

    private bool _resultShown = false;

    // HUD 只读取比赛状态，不负责修改比赛规则
    void Update()
    {
        MatchPhase phase = matchController.Phase;
        bool isFinished = phase == MatchPhase.Finished;

        txtP1Score.gameObject.SetActive(!isFinished);
        txtP2Score.gameObject.SetActive(!isFinished);
        txtTimer.gameObject.SetActive(!isFinished);

        if (isFinished)
        {
            if (!_resultShown)
            {
                string score = matchController.Player1Score > matchController.Player2Score ?
                                matchController.Player1Score.ToString() : matchController.Player2Score.ToString();
                resultPanel.Show(matchController.Winner, score);
                _resultShown = true;
            }
            return;
        }

        _resultShown = false;

        txtP1Score.text = "Player1 : " + matchController.Player1Score.ToString();
        txtP2Score.text = "Player2 : " + matchController.Player2Score.ToString();

        txtTimer.text = phase == MatchPhase.SuddenDeath ?
            "Sudden Death!" : Mathf.CeilToInt(matchController.CountdownTimer).ToString();
    }
}