using System.Numerics;
using System.Runtime.Versioning;
using Dalamud.Bindings.ImGui;
using SubmarineEtaPlanner.Ui;
using Xunit;

[assembly: SupportedOSPlatform("windows")]

namespace SubmarineEtaPlanner.Tests;

public sealed class FuelRemovalPopupTests
{
    [Fact]
    public unsafe void ModalTakesFocusCancelsAndOnlyForgetsAnOfflineCharacterAfterAClick()
    {
        var current = new CharacterFuelObservation(42, 7, "Pilot", "World", 100, DateTimeOffset.UnixEpoch, false);
        var forgotten = new List<ulong>();
        var popup = new FuelRemovalPopup(() => [current], () => default, forgotten.Add);
        var trigger = Vector2.Zero;
        var parentFocused = false;
        ImGui.CreateContext();
        try
        {
            var io = ImGui.GetIO();
            io.IniFilename = null;
            io.DisplaySize = new Vector2(1280, 720);
            io.DeltaTime = 1f / 60;
            io.Fonts.AddFontDefault();
            Assert.True(io.Fonts.Build());

            void Frame()
            {
                ImGui.NewFrame();
                ImGui.SetNextWindowSize(new Vector2(700, 400));
                ImGui.Begin("FC Setup");
                parentFocused = ImGui.IsWindowFocused();
                ImGui.PushID("stock-card");
                popup.DrawTrigger(current);
                trigger = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2;
                ImGui.PopID();
                PlannerUi.Buttons.Clear();
                popup.DrawModal();
                ImGui.End();
                ImGui.Render();
            }

            void Click(Vector2 position)
            {
                io.AddMousePosEvent(position.X, position.Y);
                Frame();
                io.AddMouseButtonEvent(0, true);
                Frame();
                io.AddMouseButtonEvent(0, false);
                Frame();
                // Allow the auto-sized popup to settle before measuring the next click.
                Frame();
                Frame();
            }

            Frame();
            Frame();
            Assert.Empty(PlannerUi.Buttons);
            Click(trigger);
            Assert.False(parentFocused);
            Assert.True(PlannerUi.ModalFocused);
            Assert.Empty(forgotten);

            Click(PlannerUi.Buttons["cancel-forget-fuel"]);
            Assert.True(parentFocused);
            Assert.Empty(PlannerUi.Buttons);
            Assert.Empty(forgotten);

            Click(trigger);
            current = current with { IsLive = true };
            Frame();
            Click(PlannerUi.Buttons["confirm-forget-fuel"]);
            Assert.Empty(forgotten);
            Assert.False(parentFocused);

            current = current with { IsLive = false };
            Frame();
            Click(PlannerUi.Buttons["confirm-forget-fuel"]);
            Assert.True(parentFocused);
            Assert.Empty(PlannerUi.Buttons);
            Assert.Equal([42UL], forgotten);
        }
        finally
        {
            ImGui.DestroyContext();
        }
    }
}
