using UnityEngine.UIElements;

namespace AMIShootingSimulation.UI
{
    internal static class UiVisibilityHelper
    {
        public static void SetVisible(VisualElement element, bool visible)
        {
            if (element == null) return;
            if (visible) element.RemoveFromClassList("hidden");
            else element.AddToClassList("hidden");
        }
    }
}
