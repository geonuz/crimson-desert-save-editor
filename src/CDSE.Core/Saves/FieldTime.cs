using System.Buffers.Binary;

namespace CDSE.Core.Saves;

public sealed record FieldClock(ulong Raw)
{
    // MercenaryClanSaveData._currentFarmUpdateDay is Raw / UnitsPerDay; stamps kept in seconds are Raw / 875.
    public const ulong UnitsPerDay = 75_600_000;
    // Shown time is not linear: the night (21:00-03:00) runs twice as fast as the day.
    public const ulong DayUnitsPerSecond = 1000, NightUnitsPerSecond = 500;
    private const ulong Dawn = 3 * 3600, Dusk = 21 * 3600, DawnRaw = Dawn * NightUnitsPerSecond, DuskRaw = DawnRaw + (Dusk - Dawn) * DayUnitsPerSecond;
    public ulong Days => Raw / UnitsPerDay;
    public ulong SecondOfDay => ShownSecond(Raw % UnitsPerDay);
    public ulong Seconds => Days * 86400 + SecondOfDay;
    public TimeSpan TimeOfDay => TimeSpan.FromSeconds(SecondOfDay);
    private static ulong ShownSecond(ulong raw) => raw < DawnRaw ? raw / NightUnitsPerSecond
        : raw < DuskRaw ? Dawn + (raw - DawnRaw) / DayUnitsPerSecond : Dusk + (raw - DuskRaw) / NightUnitsPerSecond;
    private static ulong RawOfSecond(ulong second) => second < Dawn ? second * NightUnitsPerSecond
        : second < Dusk ? DawnRaw + (second - Dawn) * DayUnitsPerSecond : DuskRaw + (second - Dusk) * NightUnitsPerSecond;
    public static FieldClock FromSeconds(ulong seconds) => new(checked(seconds / 86400 * UnitsPerDay + RawOfSecond(seconds % 86400)));
    private FieldClock Keep(FieldClock target)
    {
        ulong part = Raw - FromSeconds(Seconds).Raw;
        ulong rate = target.SecondOfDay is >= Dawn and < Dusk ? DayUnitsPerSecond : NightUnitsPerSecond;
        return new(checked(target.Raw + Math.Min(part, rate - 1)));
    }
    public FieldClock After(ulong days, ulong hours, ulong minutes) => Keep(FromSeconds(checked(Seconds + days * 86400 + hours * 3600 + minutes * 60)));
    public FieldClock At(ulong day, uint hour, uint minute) => hour >= 24 ? throw new ArgumentOutOfRangeException(nameof(hour)) : minute >= 60 ? throw new ArgumentOutOfRangeException(nameof(minute)) : Keep(FromSeconds(checked(day * 86400 + hour * 3600UL + minute * 60UL + SecondOfDay % 60)));
}

public sealed partial class SaveDocument
{
    private (SaveField Time, ulong Value, bool Current)[] FieldClocks()
    {
        var fields = SaveRecords.Read(blob, Layout, "TransformSaveData").Fields;
        var list = fields.Named("_fieldSaveDataList");
        var last = fields.Named("_lastfieldInfoKey");
        uint? current = last.Present ? (uint)last.Scalar(blob, "FieldInfoKey", 4) : null;
        var rows = list.Elements("TransformFieldSaveData").Select(r =>
        {
            var key = r.ChildFields.Named("_fieldInfoKey");
            var time = r.ChildFields.Named("_fieldTimeRaw");
            return (Key: key.Present ? (uint?)key.Scalar(blob, "FieldInfoKey", 4) : null, Time: time);
        }).Where(r => r.Time.Present).Select(r => (r.Key, r.Time, Value: r.Time.Scalar(blob, "uint64", 8))).ToArray();
        if (rows.Length == 0) throw new InvalidDataException("The save holds no field time.");
        var now = rows.FirstOrDefault(r => r.Key == current);
        if (now.Time is null) now = rows.MaxBy(r => r.Value);
        return rows.Select(r => (r.Time, r.Value, ReferenceEquals(r.Time, now.Time))).ToArray();
    }

    internal ulong FieldTime() => FieldClocks().Single(c => c.Current).Value;
    public FieldClock ReadFieldTime() => new(FieldTime());

    /// <summary>Every field's clock moves alike, so stamps in the save stay in the past; going back would put them in the future.</summary>
    public FieldClock AdvanceFieldTime(FieldClock target)
    {
        var clocks = FieldClocks();
        ulong now = clocks.Single(c => c.Current).Value;
        if (target.Raw <= now) throw new ArgumentOutOfRangeException(nameof(target), "The time can only move forward.");
        if (target.Raw - now > 36500 * FieldClock.UnitsPerDay) throw new ArgumentOutOfRangeException(nameof(target), "Move the time forward by at most 100 years.");
        ulong delta = target.Raw - now;
        Edit(clocks.Select(c =>
        {
            byte[] bytes = new byte[8];
            BinaryPrimitives.WriteUInt64LittleEndian(bytes, checked(c.Value + delta));
            return CreatePatch(c.Time.StartOffset, bytes);
        }));
        return ReadFieldTime();
    }
}
