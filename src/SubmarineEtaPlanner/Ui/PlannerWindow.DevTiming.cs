#if PLANNER_DEV
using System.Diagnostics;
using SubmarineEtaPlanner.Planner;

namespace SubmarineEtaPlanner.Ui;

public sealed partial class PlannerWindow
{
    // One local measurement per view and visible FC count. Never log fleet or character data.
    private const int DrawSamples = 200;
    private readonly double[] drawMilliseconds = new double[DrawSamples];
    private readonly long[] drawBytes = new long[DrawSamples];
    private readonly HashSet<(PlannerPage, OperationsLayout, int)> reportedViews = [];
    private (PlannerPage, OperationsLayout, int) sampledView;
    private int drawSample;
    private int drawFleetCount;

    private void RecordDevDraw(long start, long allocatedBefore)
    {
        if (this.snapshot is not { IsRunning: false } || this.refreshTask is not null ||
            this.currentPage is PlannerPage.Unlocks or PlannerPage.Settings ||
            this.currentPage == PlannerPage.Income && this.configuration.IncomeDisplayMode != IncomeDisplayMode.History)
            return;

        var bytes = GC.GetAllocatedBytesForCurrentThread() - allocatedBefore;
        var elapsed = Stopwatch.GetElapsedTime(start).TotalMilliseconds;
        var count = this.currentPage == PlannerPage.FcSetup ? 1 : this.drawFleetCount;
        var layout = this.currentPage == PlannerPage.Operations ? this.operationsLayout : default;
        var key = (this.currentPage, layout, count);
        if (count == 0 || this.reportedViews.Contains(key)) return;
        if (key != this.sampledView)
        {
            this.sampledView = key;
            this.drawSample = 0;
        }
        this.drawMilliseconds[this.drawSample] = elapsed;
        this.drawBytes[this.drawSample++] = bytes;
        if (this.drawSample < DrawSamples) return;
        this.reportedViews.Add(key);
        Array.Sort(this.drawMilliseconds);
        Array.Sort(this.drawBytes);
        const int index = DrawSamples * 95 / 100 - 1;
        var view = this.currentPage == PlannerPage.Operations ? $"Operations/{layout}" : this.currentPage.ToString();
        Plugin.Log.Information("Dev draw {View}, {Count} visible FCs, {Samples} frames. P95 {Duration:F3} ms, {Allocation} managed bytes.",
            view, count, DrawSamples, this.drawMilliseconds[index], this.drawBytes[index]);
    }
}
#endif
