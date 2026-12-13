using System.Numerics;
using Dalamud.Bindings.ImGui;
using Dalamud.Interface;

// Only the icon font and theme depend on a running game. Use native buttons with the
// same labels and IDs, recording their positions for mouse events in the test context.
namespace Dalamud.Interface
{
    internal enum FontAwesomeIcon { Trash, Times }
}

namespace SubmarineEtaPlanner.Ui
{
    internal static class PlannerUi
    {
        internal static readonly Vector4 Muted = Vector4.One;
        internal static readonly Vector4 Amber = Vector4.One;
        internal static readonly Dictionary<string, Vector2> Buttons = [];
        internal static bool ModalFocused { get; private set; }

        internal static bool IconButtonWithText(string id, FontAwesomeIcon icon, string label)
        {
            ModalFocused = ImGui.IsWindowFocused();
            var clicked = ImGui.Button($"{label}##{id}", Vector2.Zero);
            Buttons[id] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
            return clicked;
        }
    }
}
