using UnityEngine;

namespace BattleForYourSoul.UI
{
    /// <summary>
    /// Keeps UI inside the display's safe area. On iOS in landscape the notch / Dynamic Island and
    /// the rounded corners cover part of the screen, so edge-anchored HUD elements must be inset.
    /// On displays without cutouts Screen.safeArea covers the whole screen and nothing moves.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class SafeAreaFitter : MonoBehaviour
    {
        private RectTransform _rectTransform;
        private Rect _appliedSafeArea;
        private Vector2Int _appliedScreenSize;

        private void Awake()
        {
            _rectTransform = GetComponent<RectTransform>();
            Apply();
        }

        private void Update()
        {
            // Orientation changes and cutouts can appear/disappear at runtime, so re-check cheaply.
            Apply();
        }

        private void Apply()
        {
            var screenSize = new Vector2Int(Screen.width, Screen.height);
            Rect safeArea = Screen.safeArea;
            if (screenSize == _appliedScreenSize && safeArea == _appliedSafeArea)
                return;

            _appliedScreenSize = screenSize;
            _appliedSafeArea = safeArea;

            if (screenSize.x <= 0 || screenSize.y <= 0)
                return;

            // Normalized anchors map the safe rectangle onto the canvas root rect, which is what
            // CanvasScaler uses for ScaleWithScreenSize.
            _rectTransform.anchorMin = new Vector2(safeArea.xMin / screenSize.x, safeArea.yMin / screenSize.y);
            _rectTransform.anchorMax = new Vector2(safeArea.xMax / screenSize.x, safeArea.yMax / screenSize.y);
            _rectTransform.offsetMin = Vector2.zero;
            _rectTransform.offsetMax = Vector2.zero;
        }
    }
}
