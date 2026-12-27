using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using StardewValley;
using StardewValley.Menus;

namespace CropInsight;

internal sealed partial class ModEntry
{
    private const int MorningTime = 600;
    private const int EndOfDayTime = 2600;
    private const int MinutesPerHour = 60;
    private const int HoursPerDay = 24;
    private const int ClockMinutesPerDay = HoursPerDay * MinutesPerHour;

    // These processors use the normal held item timer. Casks use a separate aging counter.
    // 这些加工设备使用通用的成品计时器。木桶陈酿使用单独的计数方式。
    private static readonly HashSet<string> TimedProcessingMachines = new(StringComparer.Ordinal)
    {
        "(BC)12", "(BC)13", "(BC)15", "(BC)16", "(BC)17", "(BC)19", "(BC)20", "(BC)24", "(BC)25", "(BC)90",
        "(BC)114", "(BC)158", "(BC)182", "(BC)211", "(BC)265",
        "(BC)Anvil", "(BC)BaitMaker", "(BC)Dehydrator", "(BC)FishSmoker", "(BC)HeavyFurnace"
    };

    private void DrawProcessingTooltip(SpriteBatch spriteBatch)
    {
        Vector2 tile = this.Helper.Input.GetCursorPosition().Tile;
        if (!Game1.currentLocation.Objects.TryGetValue(tile, out var machine)
            || !TimedProcessingMachines.Contains(machine.QualifiedItemId)
            || machine.heldObject.Value is not { } product)
        {
            return;
        }

        var data = machine.GetMachineData();
        bool onlyCompleteOvernight = data?.OnlyCompleteOvernight == true;
        string status;
        if (machine.readyForHarvest.Value || (machine.MinutesUntilReady <= 0 && !onlyCompleteOvernight))
            status = this.Helper.Translation.Get("tooltip.machine-ready");
        else if (data?.PreventTimePass is { Count: > 0 } && !machine.ShouldTimePassForMachine())
            status = this.Helper.Translation.Get("tooltip.machine-paused");
        else
            status = this.GetProcessingTimeText(machine.MinutesUntilReady, Game1.timeOfDay, onlyCompleteOvernight);

        IClickableMenu.drawHoverText(spriteBatch, $"{product.DisplayName}\n{status}", Game1.smallFont);
    }

    private string GetProcessingTimeText(int minutesUntilReady, int timeOfDay, bool onlyCompleteOvernight)
    {
        int clockMinutes = GetProcessingRemainingClockMinutes(minutesUntilReady, timeOfDay, onlyCompleteOvernight);
        string duration;
        if (clockMinutes < MinutesPerHour)
        {
            duration = this.Helper.Translation.Get("tooltip.machine-less-than-hour");
        }
        else
        {
            int totalHours = (clockMinutes + MinutesPerHour - 1) / MinutesPerHour;
            int days = Math.DivRem(totalHours, HoursPerDay, out int hours);
            duration = days > 0
                ? this.Helper.Translation.Get("tooltip.machine-days-hours", new { days, hours })
                : this.Helper.Translation.Get("tooltip.machine-hours", new { hours });
        }

        return this.Helper.Translation.Get("tooltip.machine-time", new { duration });
    }

    /// <summary>Projects the live machine timer onto the game clock. / 将机器当前计时转换为游戏时钟上的剩余时间。</summary>
    internal static int GetProcessingRemainingClockMinutes(int minutesUntilReady, int timeOfDay, bool onlyCompleteOvernight)
    {
        int todayMinutes = Utility.CalculateMinutesBetweenTimes(timeOfDay, EndOfDayTime);
        if (!onlyCompleteOvernight && minutesUntilReady <= todayMinutes)
            return Math.Max(0, minutesUntilReady);

        int awakeMinutesPerDay = Utility.CalculateMinutesBetweenTimes(MorningTime, EndOfDayTime);
        int clockMinutesUntilMorning = todayMinutes + ClockMinutesPerDay - awakeMinutesPerDay;
        int processingMinutesUntilMorning = Utility.CalculateMinutesUntilMorning(timeOfDay);
        if (minutesUntilReady <= processingMinutesUntilMorning)
            return clockMinutesUntilMorning;

        // The game advances machines by extra minutes overnight and makes finished products available at 6 AM.
        // 游戏会在夜间额外推进机器计时，夜间完成的产品会在早上六点开放领取。
        int processingMinutesPerDay = Utility.CalculateMinutesUntilMorning(MorningTime);
        int afterMorning = minutesUntilReady - processingMinutesUntilMorning;
        int fullDays = Math.DivRem(afterMorning - 1, processingMinutesPerDay, out int lastDayMinutes);
        lastDayMinutes += 1;
        int lastDayClockMinutes = !onlyCompleteOvernight && lastDayMinutes <= awakeMinutesPerDay
            ? lastDayMinutes
            : ClockMinutesPerDay;
        return clockMinutesUntilMorning + fullDays * ClockMinutesPerDay + lastDayClockMinutes;
    }
}
