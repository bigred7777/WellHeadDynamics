using System;
using System.Collections.Generic;
using System.Linq;
using WellheadDynamics.WellStrap.Gauging;

namespace WellheadDynamics.WellStrap.DemoData;

/// <summary>
/// Plans tanks, meters and ninety days of gauging for demo batteries, ending the day before the load
/// so today's sheet is left for the user. Each battery is run as a small simulation: its wells make
/// oil, water and gas every day, tanks fill, and a tank is hauled when it passes 60% full. Numbers
/// are drawn from a generator seeded by the battery's name, so a battery always gets the same plan
/// whichever batteries are beside it.
/// </summary>
public static class DemoGaugingPlanBuilder
{
    private const int Seed = 20261208;

    public const int Days = 90;

    // Batteries whose plan shows one particular case each.
    public const string StrapTableCase = "Mesa Verde Central";
    public const string DirectEntryCase = "Cottonwood North";
    public const string MissedDaysCase = "Cottonwood South";
    public const string ReplacedMeterCase = "Red Bluff Battery";
    public const string WaterInOilCase = "Antelope Flat Battery";
    public const string ClosedCase = "Sand Creek East";

    /// <summary>Days into the period (0 is the first) on which the cases happen.</summary>
    public const int RestrapDay = 45;

    public static readonly int[] MissedDays = { 30, 31 };
    public const int ReplacementDay = 60;

    /// <summary>From this day on, the first haul of the strap-table battery is split over two tickets.</summary>
    public const int SplitLoadFromDay = 50;

    public static readonly string[] MeterTypes = { "Orifice", "Turbine", "Ultrasonic" };
    public static readonly string[] Haulers = { "Caprock Crude Hauling", "High Plains Transport", "Mesa Water Service" };

    /// <summary>A haul leaves this much in an oil tank, and this much in a water tank. Inches.</summary>
    private const decimal OilHeel = 12;

    private const decimal WaterHeel = 6;
    private const decimal HaulAt = 0.6m;

    /// <summary>The most a battery makes in a day, so no tank can run over across two missed days.</summary>
    private const decimal MostPerDay = 55;

    public static DemoGaugingPlan Build(IReadOnlyList<DemoBatteryInfo> batteries, DateOnly today)
    {
        return new DemoGaugingPlan(
            MeterTypes.ToList(), Haulers.ToList(), batteries.Select(x => BuildBattery(x, today)).ToList());
    }

    private static DemoBatteryGauging BuildBattery(DemoBatteryInfo info, DateOnly today)
    {
        var name = info.Name;
        var random = new Random(SeedFor(name));
        var start = today.AddDays(-Days);
        DateOnly Date(int day) => start.AddDays(day);
        var order = Math.Max(DemoDataPlanBuilder.BatteryNames.ToList().IndexOf(name), 0);

        // What the wells make in a day.
        var perWellOil = 2 + random.Next(0, 9) * 0.5m;
        var oilRate = Math.Min(info.ActiveOilWells * perWellOil + info.ActiveGasWells * 1.5m, MostPerDay);
        var waterRate = Math.Min(oilRate * (0.5m + random.Next(0, 6) * 0.25m), MostPerDay);
        var gasRate = info.ActiveOilWells * (10 + random.Next(0, 21)) + info.ActiveGasWells * (150 + random.Next(0, 151));
        decimal Noise() => 0.85m + random.Next(0, 31) / 100m;

        var closedThrough = name == ClosedCase ? today.AddDays(-today.Day) : (DateOnly?)null;

        if (name == DirectEntryCase)
        {
            var directs = Enumerable.Range(0, Days)
                .Select(day => new DemoDirect(
                    Date(day), GaugingMath.Round(oilRate * Noise()), GaugingMath.Round(waterRate * Noise()), Math.Round(gasRate * Noise())))
                .ToList();
            return new DemoBatteryGauging(name, new List<DemoTank>(), new List<DemoMeter>(), directs, closedThrough);
        }

        // Which days nobody might come: now and then a single day, never beside one of the named days.
        var mayMiss = new bool[Days];
        for (var day = 2; day < Days - 2; day++)
        {
            mayMiss[day] = random.Next(0, 100) < 3 && !mayMiss[day - 1];
        }

        foreach (var day in MissedDays.Concat(new[] { RestrapDay, ReplacementDay }).SelectMany(x => new[] { x - 1, x, x + 1 }))
        {
            mayMiss[day] = false;
        }

        var namedMiss = name == MissedDaysCase;

        // Tanks sized to the battery: a day's oil is never more than about a tenth of a tank.
        var (capacity, height, factor) = oilRate < 18 ? (210m, 180m, 1.17m) : oilRate < 28 ? (300m, 180m, 1.67m)
            : oilRate < 38 ? (400m, 240m, 1.67m) : (500m, 300m, 1.67m);
        var oilTankCount = name == StrapTableCase ? 3 : Math.Clamp(1 + (int)(oilRate / 20), 1, 4);
        var oilTanks = Enumerable.Range(1, oilTankCount)
            .Select(i => new TankState(new DemoTank(
                i.ToString(), TankProduct.Oil, capacity, height, factor, new List<DemoStrapTable>(), new List<DemoGauge>(),
                new List<DemoTicket>())) { Level = OilHeel })
            .ToList();
        oilTanks[0].Level = Quarter(height * (0.2m + random.Next(0, 30) / 100m));

        if (name == StrapTableCase)
        {
            // Tank 1 is paid on a strap table, and was strapped again part-way through the period.
            oilTanks[0].Tank.StrapTables.Add(new DemoStrapTable(start.AddDays(-365), StrapRows(height, factor - 0.005m)));
            oilTanks[0].Tank.StrapTables.Add(new DemoStrapTable(Date(RestrapDay), StrapRows(height, factor + 0.005m)));
        }

        var hasWaterMeter = order % 4 == 3;
        TankState? waterTank = null;
        if (!hasWaterMeter)
        {
            var (waterCapacity, waterHeight) = waterRate < 28 ? (300m, 180m) : waterRate < 38 ? (400m, 240m) : (500m, 300m);
            waterTank = new TankState(new DemoTank(
                "Water", TankProduct.Water, waterCapacity, waterHeight, 1.67m, new List<DemoStrapTable>(), new List<DemoGauge>(),
                new List<DemoTicket>())) { Level = Quarter(waterHeight * (0.1m + random.Next(0, 30) / 100m)) };
        }

        var gasSales = new MeterState(new DemoMeter("Gas sales", MeterProduct.Gas, MeterCounts.Counted, "Orifice", new List<DemoReading>()))
        {
            Total = 10000 + random.Next(0, 900000)
        };
        MeterState? leaseUse = order % 3 == 0
            ? new MeterState(new DemoMeter("Lease use", MeterProduct.Gas, MeterCounts.NotCounted, "Turbine", new List<DemoReading>()))
            {
                Total = 500 + random.Next(0, 20000)
            }
            : null;
        MeterState? waterMeter = hasWaterMeter
            ? new MeterState(new DemoMeter("Water", MeterProduct.Water, MeterCounts.Counted, "Turbine", new List<DemoReading>()))
            {
                Total = 1000 + random.Next(0, 50000)
            }
            : null;

        var filling = 0;
        var ticketNumber = 1000 + random.Next(0, 8000);
        var splitDone = false;
        var prefix = new string(name.Split(' ').Select(x => x[0]).ToArray());

        for (var day = 0; day < Days; day++)
        {
            // The wells make what they make, whether or not anyone comes to gauge it.
            var tank = oilTanks[filling];
            var rise = oilRate * Noise() / tank.Tank.BarrelsPerInch;
            var before = tank.Level;
            tank.Level = Math.Min(Quarter(tank.Level + rise), tank.Tank.HeightInches);
            if (name == WaterInOilCase && day % 4 == 2 && tank.WaterInOil < 8 && (tank.Level - before) * tank.Tank.BarrelsPerInch >= 1)
            {
                tank.WaterInOil += 0.5m;
            }

            var water = waterRate * Noise();
            if (waterTank != null)
            {
                waterTank.Level = Math.Min(Quarter(waterTank.Level + water / waterTank.Tank.BarrelsPerInch), waterTank.Tank.HeightInches);
            }
            else if (waterMeter != null)
            {
                waterMeter.Total += Math.Round(water);
            }

            var gas = Math.Round(gasRate * Noise());
            gasSales.Total += gas;
            if (leaseUse != null)
            {
                leaseUse.Total += Math.Round(gas * 0.05m);
            }

            // A day is only missed when no tank is near needing a haul. A gauge missed just before a haul
            // would be estimated on the line down to the emptied tank, and show oil that was never lost.
            var oilAt = tank.Tank.HeightInches * HaulAt;
            var oilMost = oilRate * 1.15m / tank.Tank.BarrelsPerInch;
            var waterAt = waterTank == null ? 0 : waterTank.Tank.HeightInches * HaulAt;
            var waterMost = waterTank == null ? 0 : waterRate * 1.15m / waterTank.Tank.BarrelsPerInch;
            var roomToMiss = tank.Level + oilMost < oilAt && (waterTank == null || waterTank.Level + waterMost < waterAt);
            // The same battery's pumper has not turned in the last day yet, so the Today page has a gauge to chase.
            if ((namedMiss && (MissedDays.Contains(day) || day == Days - 1)) || (mayMiss[day] && roomToMiss))
            {
                continue;
            }

            // The day before the two named missed days, anything that would need hauling before the
            // pumper is back is hauled early.
            var early = namedMiss && day == MissedDays[0] - 1;
            var date = Date(day);
            if (tank.Level >= oilAt || (early && tank.Level + 3 * oilMost >= oilAt && tank.Level > OilHeel))
            {
                var hauler = Haulers[random.Next(0, 2)];
                var split = name == StrapTableCase && !splitDone && day >= SplitLoadFromDay;
                var stops = split
                    ? new[] { tank.Level, Quarter((tank.Level + OilHeel) / 2), OilHeel }
                    : new[] { tank.Level, OilHeel };
                for (var i = 1; i < stops.Length; i++)
                {
                    tank.Tank.Tickets.Add(new DemoTicket(
                        date, $"{prefix}-{ticketNumber++}", stops[i - 1], stops[i], null, "Sale", hauler,
                        random.Next(1, 7) / 10m, 36 + random.Next(0, 61) / 10m, 40 + random.Next(0, 46)));
                }

                splitDone |= split;
                tank.Level = OilHeel;
                filling = (filling + 1) % oilTanks.Count;
            }

            if (waterTank != null
                && (waterTank.Level >= waterAt || (early && waterTank.Level + 3 * waterMost >= waterAt && waterTank.Level > WaterHeel)))
            {
                waterTank.Tank.Tickets.Add(new DemoTicket(
                    date, $"{prefix}-W{ticketNumber++}", null, null,
                    GaugingMath.Round((waterTank.Level - WaterHeel) * waterTank.Tank.BarrelsPerInch), "Disposal", Haulers[2], null, null, null));
                waterTank.Level = WaterHeel;
            }

            foreach (var state in waterTank == null ? oilTanks : oilTanks.Append(waterTank))
            {
                state.Tank.Gauges.Add(new DemoGauge(date, state.Level, state.WaterInOil));
            }

            if (name == ReplacedMeterCase && day == ReplacementDay)
            {
                // The old meter came out after yesterday's reading; the new one started at zero and shows
                // today's volume. The adjustment adds back the old meter's last reading.
                var last = gasSales.Meter.Readings[^1].Reading;
                gasSales.Total = gas;
                gasSales.Meter.Readings.Add(new DemoReading(date, gas, last, "Meter replaced. Adjustment is the old meter's last reading."));
            }
            else
            {
                gasSales.Meter.Readings.Add(new DemoReading(date, gasSales.Total, 0, null));
            }

            foreach (var meter in new[] { leaseUse, waterMeter }.Where(x => x != null))
            {
                meter!.Meter.Readings.Add(new DemoReading(date, meter.Total, 0, null));
            }
        }

        var tanks = oilTanks.Select(x => x.Tank).ToList();
        if (waterTank != null)
        {
            tanks.Add(waterTank.Tank);
        }

        var meters = new[] { gasSales, leaseUse, waterMeter }.Where(x => x != null).Select(x => x!.Meter).ToList();
        return new DemoBatteryGauging(name, tanks, meters, new List<DemoDirect>(), closedThrough);
    }

    /// <summary>A strap table with a row every two feet.</summary>
    private static List<StrapRow> StrapRows(decimal height, decimal barrelsPerInch)
    {
        var rows = new List<StrapRow>();
        for (var h = 24m; h <= height; h += 24)
        {
            rows.Add(new StrapRow(h, GaugingMath.Round(h * barrelsPerInch), barrelsPerInch));
        }

        return rows;
    }

    private static decimal Quarter(decimal inches) => Math.Round(inches * 4, MidpointRounding.AwayFromZero) / 4;

    private static int SeedFor(string batteryName)
    {
        unchecked
        {
            var hash = (uint)2166136261;
            foreach (var c in batteryName)
            {
                hash = (hash ^ c) * 16777619;
            }

            return (int)(hash ^ Seed);
        }
    }

    private sealed class TankState
    {
        public TankState(DemoTank tank)
        {
            Tank = tank;
        }

        public DemoTank Tank { get; }
        public decimal Level { get; set; }
        public decimal WaterInOil { get; set; }
    }

    private sealed class MeterState
    {
        public MeterState(DemoMeter meter)
        {
            Meter = meter;
        }

        public DemoMeter Meter { get; }
        public decimal Total { get; set; }
    }
}
