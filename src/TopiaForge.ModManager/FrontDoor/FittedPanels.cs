using TopiaForge.Mods.UnityUi;

namespace TopiaForge.ModManager
{
    /// <summary>
    /// A kit panel laid out around its content, for the main menu's views. A panel has no layout group or layout element of
    /// its own, so in a column it takes no height, and a column built inside it keeps the 100 by 100 a RectTransform made by
    /// script starts with. A column takes the panel's place in the layout instead: its parent gives it its width, which it
    /// stretches what is built in it to, its content gives it its height, and the panel's chrome is stretched behind that
    /// content, outside the layout. Build in the column returned.
    /// </summary>
    internal static class FittedPanels
    {
        internal static TopiaForgeContainer FittedPanel(this TopiaForgeContainer parent, TopiaForgePanelStyle style)
        {
            var frame = parent.Column(TopiaForgeGap.None);
            frame.Panel(style).Free().Stretch();
            return frame;
        }
    }
}
