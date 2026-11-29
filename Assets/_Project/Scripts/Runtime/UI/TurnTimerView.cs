using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Vaultbreakers.Core.Match;
using Vaultbreakers.Core.Turn;

namespace Vaultbreakers.Runtime.UI
{
    /// <summary>
    /// Radial decision clock shown next to the active player's portrait. Pure view: reads TurnTimer, never ticks it.
    /// Colour shifts to warning red at 5 s and the reaction clock uses a different shape so it is readable in
    /// peripheral vision on a shared TV and on the Switch handheld screen.
    /// </summary>
    public sealed class TurnTimerView : MonoBehaviour
    {
        [SerializeField] private Image fill;
        [SerializeField] private TMP_Text label;
        [SerializeField] private GameObject bankBadge;
        [SerializeField] private GameObject pausedBadge;
        [SerializeField] private Color normal = new Color(0.30f, 0.85f, 0.75f);
        [SerializeField] private Color warning = new Color(0.95f, 0.30f, 0.25f);
        [SerializeField] private Color reaction = new Color(0.95f, 0.75f, 0.20f);

        private TurnTimer _timer;
        private float _startValue = 1f;
        private int _lastShownSecond = -1;

        public void Construct(TurnTimer timer)
        {
            _timer = timer;
            gameObject.SetActive(false);
        }

        private void LateUpdate()
        {
            if (_timer == null) return;
            bool show = _timer.Running;
            if (gameObject.activeSelf != show) { gameObject.SetActive(show); _startValue = Mathf.Max(1f, _timer.Remaining); }
            if (!show) return;

            float remaining = Mathf.Max(0f, _timer.Remaining);
            fill.fillAmount = remaining / _startValue;
            fill.color = remaining <= _timer.WarningThreshold ? warning : (_timer.Kind == InputKind.Reaction ? reaction : normal);
            bankBadge.SetActive(_timer.InBankTime);
            pausedBadge.SetActive(_timer.Paused);

            int second = Mathf.CeilToInt(remaining);
            if (second != _lastShownSecond) // avoid re-building TMP text (and its GC) every frame
            {
                _lastShownSecond = second;
                label.SetText("{0}", second);
            }
        }
    }
}
