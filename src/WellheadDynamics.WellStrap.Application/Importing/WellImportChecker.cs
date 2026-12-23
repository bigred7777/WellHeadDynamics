using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Volo.Abp;
using WellheadDynamics.WellStrap.Lists;
using WellheadDynamics.WellStrap.Operators;
using WellheadDynamics.WellStrap.Wells;

namespace WellheadDynamics.WellStrap.Importing;

/// <summary>Something a row names: the one already here, or, with no id, one to be added under that spelling.</summary>
public sealed record NameRef(Guid? Id, string Name);

/// <summary>One good row, worked out: what the loader needs to add the well and nothing it has to look up again.</summary>
public sealed record ReadyWell(
    int Row, NameRef Operator, NameRef Lease, string WellNumber, string? ApiNumber, Guid StatusId, DateOnly StatusSince,
    NameRef? Battery, NameRef? Field, NameRef? Route, NameRef? Foreman, Guid? ClassId, Guid? LiftTypeId,
    DateOnly? SpudDate, decimal? TotalDepth, decimal? Latitude, decimal? Longitude,
    decimal? WorkingInterest, decimal? NetOilInterest, decimal? NetGasInterest,
    string? RegulatoryId, string? RegulatoryLeaseName, string? RegulatoryWellNumber, string? Comments);

public sealed record WellImportOutcome(WellImportCheckDto Check, IReadOnlyList<ReadyWell> Ready);

/// <summary>
/// Judges a sheet of wells against what an organization has. It reads and writes nothing: the same
/// sheet and the same world give the same answer. Every limit is the one a well's own page keeps.
/// </summary>
public static class WellImportChecker
{
    // SaveWellboreDto.TotalDepth's range. A test compares these with the attribute.
    public const decimal MinDepth = 0;
    public const decimal MaxDepth = 60000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static readonly StringComparer NoCase = StringComparer.OrdinalIgnoreCase;
    private static readonly HashSet<string> Known = WellImportColumns.All.Select(x => x.Key).ToHashSet();

    private const string LeftAlone = " It will be left as it is.";

    /// <summary>New names of one kind, in the order the file first has them, each under one spelling.</summary>
    private sealed class NewNames
    {
        private readonly Dictionary<string, string> _spelling = new(NoCase);
        public List<(string Scope, string Name)> InOrder { get; } = new();

        /// <param name="scope">What the name is unique within: an operator for a lease, nothing otherwise.</param>
        public string Spelling(string scope, string name, bool keep)
        {
            var key = $"{scope}\n{name}";
            if (_spelling.TryGetValue(key, out var first))
            {
                return first;
            }

            if (keep)
            {
                _spelling[key] = name;
                InOrder.Add((scope, name));
            }

            return name;
        }
    }

    public static WellImportOutcome Check(Sheet sheet, ImportWorld world, DateOnly today)
    {
        var have = sheet.Headings.Select(SheetReader.Key).ToHashSet();
        if (WellImportColumns.Needed.FirstOrDefault(x => !have.Contains(x.Key)) is { } missing)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellImport.MissingColumn).WithData("Column", missing.Heading);
        }

        // The template's example row, left in, is not a well.
        var rows = sheet.Rows.Where(x => !string.Equals(x[WellImportColumns.Operator.Key], WellImportColumns.ExampleOperator, StringComparison.OrdinalIgnoreCase)).ToList();
        if (rows.Count == 0)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.WellImport.NoRows);
        }

        var check = new WellImportCheckDto
        {
            SheetName = sheet.Name, RowCount = rows.Count, IgnoredHeadings = sheet.Headings.Where(x => !Known.Contains(SheetReader.Key(x))).ToList()
        };
        var ready = new List<ReadyWell>();
        var operators = new NewNames();
        var leases = new NewNames();
        var batteries = new NewNames();
        var fields = new NewNames();
        var routes = new NewNames();
        var foremen = new NewNames();
        var seenByPlace = new Dictionary<string, int>(NoCase);
        var seenByApi = new Dictionary<string, int>();

        foreach (var row in rows)
        {
            var reasons = new List<string>();
            string? Text(ImportColumn column, int max)
            {
                var value = row[column.Key]?.Trim();
                if (string.IsNullOrEmpty(value))
                {
                    if (column.Needed)
                    {
                        reasons.Add($"{column.Heading} is missing.");
                    }

                    return null;
                }

                if (value.Length > max)
                {
                    reasons.Add($"{column.Heading} is longer than {max} characters.");
                    return null;
                }

                return value;
            }

            decimal? Number(ImportColumn column, decimal min, decimal max)
            {
                var value = row[column.Key]?.Trim();
                if (string.IsNullOrEmpty(value))
                {
                    return null;
                }

                if (!decimal.TryParse(value, NumberStyles.Number, Invariant, out var number))
                {
                    reasons.Add($"{column.Heading} \"{value}\" is not a number.");
                    return null;
                }

                if (number < min || number > max)
                {
                    reasons.Add($"{column.Heading} {value} must be from {min.ToString(Invariant)} to {max.ToString(Invariant)}.");
                    return null;
                }

                return number;
            }

            DateOnly? Date(ImportColumn column)
            {
                var value = row[column.Key]?.Trim();
                if (string.IsNullOrEmpty(value))
                {
                    return null;
                }

                if (DateOnly.TryParseExact(value, "yyyy-MM-dd", Invariant, DateTimeStyles.None, out var date))
                {
                    return date;
                }

                reasons.Add($"{column.Heading} \"{value}\" is not a date. Write it as 2026-06-15.");
                return null;
            }

            // One the organization must already have, and still offer.
            Guid? OneOf(ImportColumn column, List<WorldName> list, string plural)
            {
                var value = row[column.Key]?.Trim();
                if (string.IsNullOrEmpty(value))
                {
                    if (column.Needed)
                    {
                        reasons.Add($"{column.Heading} is missing.");
                    }

                    return null;
                }

                var found = list.FirstOrDefault(x => NoCase.Equals(x.Name.Trim(), value));
                if (found == null)
                {
                    reasons.Add($"{column.Heading} \"{value}\" is not one of the {plural} set up here. See the Lists sheet of the template.");
                    return null;
                }

                if (!found.IsActive)
                {
                    reasons.Add($"{column.Heading} \"{found.Name}\" is no longer offered here. Offer it again under Setup, Lists, or use another.");
                    return null;
                }

                return found.Id;
            }

            // One that is added when the organization has none of that name.
            NameRef? Named(ImportColumn column, string? value, IEnumerable<(Guid Id, string Name, bool IsActive)> existing)
            {
                if (value == null)
                {
                    return null;
                }

                var found = existing.FirstOrDefault(x => NoCase.Equals(x.Name.Trim(), value));
                if (found.Name == null)
                {
                    return new NameRef(null, value);
                }

                if (!found.IsActive)
                {
                    reasons.Add($"{column.Heading} \"{found.Name}\" is here but no longer in use. Put it back in use under Setup, or name another.");
                    return null;
                }

                return new NameRef(found.Id, found.Name);
            }

            static IEnumerable<(Guid, string, bool)> Of(IEnumerable<WorldName> list) => list.Select(x => (x.Id, x.Name, x.IsActive));

            var operatorName = Text(WellImportColumns.Operator, OperatorConsts.MaxNameLength);
            var leaseName = Text(WellImportColumns.Lease, OperatorConsts.MaxNameLength);
            var number = Text(WellImportColumns.WellNumber, WellConsts.MaxWellNumberLength);
            var theOperator = Named(WellImportColumns.Operator, operatorName, Of(world.Operators));
            var lease = leaseName == null || theOperator == null
                ? null
                : theOperator.Id is { } operatorId
                    ? Named(WellImportColumns.Lease, leaseName, world.Leases.Where(x => x.OperatorId == operatorId).Select(x => (x.Id, x.Name, true)))
                    : new NameRef(null, leaseName);

            string? api = null;
            var apiText = row[WellImportColumns.ApiNumber.Key]?.Trim();
            if (!string.IsNullOrEmpty(apiText))
            {
                var digits = new string(apiText.Where(char.IsAsciiDigit).ToArray());
                if (digits.Length is 10 or 12 or 14)
                {
                    api = digits;
                }
                else
                {
                    reasons.Add($"API number \"{apiText}\" must have 10, 12 or 14 digits.");
                }
            }

            var dto = new ImportRowDto { Row = row.Number, Well = leaseName == null ? "" : number == null ? leaseName : $"{lease?.Name ?? leaseName} # {number}" };
            check.Rows.Add(dto);

            // A well that is here is left alone whatever else its row says.
            var apiPart = api == null ? null : ApiNumber.WellPart(api);
            var hereBy = apiPart != null && world.Wells.Any(x => x.ApiWellPart == apiPart)
                ? "Same API number as a well already here."
                : lease?.Id is { } leaseId && number != null && world.Wells.Any(x => x.LeaseId == leaseId && NoCase.Equals(x.WellNumber.Trim(), number))
                    ? "A well of this lease and number is already here."
                    : null;
            if (hereBy != null)
            {
                dto.Verdict = ImportRowVerdict.AlreadyHere;
                dto.Reasons.Add(hereBy + LeftAlone);
                continue;
            }

            var statusId = OneOf(WellImportColumns.Status, world.Statuses, "statuses");
            var since = Date(WellImportColumns.StatusSince);
            if (since > today)
            {
                reasons.Add($"Status since {since:yyyy-MM-dd} is after today. A status cannot begin in the future.");
            }

            var battery = Named(WellImportColumns.Battery, Text(WellImportColumns.Battery, OperatorConsts.MaxNameLength), world.Batteries.Select(x => (x.Id, x.Name, x.IsActive)));
            var field = Named(WellImportColumns.Field, Text(WellImportColumns.Field, ListConsts.MaxNameLength), Of(world.Fields));
            var route = Named(WellImportColumns.Route, Text(WellImportColumns.Route, ListConsts.MaxNameLength), Of(world.Routes));
            var foreman = Named(WellImportColumns.Foreman, Text(WellImportColumns.Foreman, ListConsts.MaxNameLength), Of(world.Foremen));
            var classId = OneOf(WellImportColumns.Class, world.Classes, "classes");
            var liftTypeId = OneOf(WellImportColumns.LiftType, world.LiftTypes, "lift types");
            var spud = Date(WellImportColumns.SpudDate);
            var depth = Number(WellImportColumns.TotalDepth, MinDepth, MaxDepth);
            var hasLatitude = !string.IsNullOrWhiteSpace(row[WellImportColumns.Latitude.Key]);
            var hasLongitude = !string.IsNullOrWhiteSpace(row[WellImportColumns.Longitude.Key]);
            var latitude = Number(WellImportColumns.Latitude, -90, 90);
            var longitude = Number(WellImportColumns.Longitude, -180, 180);
            if (hasLatitude != hasLongitude)
            {
                reasons.Add("Latitude and Longitude go together: give both or neither.");
            }

            // Percent in the file; the product keeps a fraction.
            var working = Number(WellImportColumns.WorkingInterest, 0, 100) / 100;
            var netOil = Number(WellImportColumns.NetOilInterest, 0, 100) / 100;
            var netGas = Number(WellImportColumns.NetGasInterest, 0, 100) / 100;
            var regulatoryId = Text(WellImportColumns.RegulatoryId, WellConsts.MaxRegulatoryIdLength);
            var regulatoryLease = Text(WellImportColumns.RegulatoryLeaseName, WellConsts.MaxNameLength);
            var regulatoryWell = Text(WellImportColumns.RegulatoryWellNumber, WellConsts.MaxOfficialWellNumberLength);
            var comments = Text(WellImportColumns.Comments, WellConsts.MaxCommentsLength);

            // The same well earlier in the file: by its API number, or by operator, lease and number.
            var place = theOperator == null || lease == null || number == null ? null : $"{theOperator.Name}\n{lease.Name}\n{number}";
            var earlier = apiPart != null && seenByApi.TryGetValue(apiPart, out var byApi) ? byApi
                : place != null && seenByPlace.TryGetValue(place, out var byPlace) ? byPlace : (int?)null;
            if (earlier != null)
            {
                reasons.Add($"The same well is on row {earlier}.");
            }

            if (apiPart != null)
            {
                seenByApi.TryAdd(apiPart, row.Number);
            }

            if (place != null)
            {
                seenByPlace.TryAdd(place, row.Number);
            }

            if (reasons.Count > 0 || theOperator == null || lease == null || number == null || statusId == null)
            {
                dto.Verdict = ImportRowVerdict.Wrong;
                dto.Reasons = reasons;
                continue;
            }

            // Good. New names are kept under the spelling the file first gave them.
            NameRef One(NewNames names, NameRef name, string scope = "") => name.Id != null ? name : name with { Name = names.Spelling(scope, name.Name, keep: true) };
            NameRef? Maybe(NewNames names, NameRef? name) => name == null ? null : One(names, name);

            theOperator = One(operators, theOperator);
            lease = One(leases, lease, theOperator.Name);
            dto.Verdict = ImportRowVerdict.Good;
            ready.Add(new ReadyWell(
                row.Number, theOperator, lease, number, api, statusId.Value, since ?? today,
                Maybe(batteries, battery), Maybe(fields, field), Maybe(routes, route), Maybe(foremen, foreman), classId, liftTypeId,
                spud, depth, latitude, longitude, working, netOil, netGas, regulatoryId, regulatoryLease, regulatoryWell, comments));
        }

        check.Good = check.Rows.Count(x => x.Verdict == ImportRowVerdict.Good);
        check.Wrong = check.Rows.Count(x => x.Verdict == ImportRowVerdict.Wrong);
        check.AlreadyHere = check.Rows.Count(x => x.Verdict == ImportRowVerdict.AlreadyHere);

        // A lease is named with its operator only when two operators have a new lease of that name.
        var shared = leases.InOrder.GroupBy(x => x.Name, NoCase).Where(x => x.Count() > 1).Select(x => x.Key).ToHashSet(NoCase);
        void Add(string kind, IEnumerable<string> names)
        {
            var list = names.ToList();
            if (list.Count > 0)
            {
                check.WouldAdd.Add(new ImportNewNamesDto { Kind = kind, Names = list });
            }
        }

        Add("Operators", operators.InOrder.Select(x => x.Name));
        Add("Leases", leases.InOrder.Select(x => shared.Contains(x.Name) ? $"{x.Name} ({x.Scope})" : x.Name));
        Add("Batteries", batteries.InOrder.Select(x => x.Name));
        Add("Fields", fields.InOrder.Select(x => x.Name));
        Add("Routes", routes.InOrder.Select(x => x.Name));
        Add("Foremen", foremen.InOrder.Select(x => x.Name));

        LookAlikes(check, "operator", operators, _ => world.Operators.Select(x => x.Name));
        LookAlikes(check, "lease", leases, scope => world.Leases.Where(l => world.Operators.Any(o => o.Id == l.OperatorId && NoCase.Equals(o.Name.Trim(), scope))).Select(x => x.Name));
        LookAlikes(check, "battery", batteries, _ => world.Batteries.Select(x => x.Name));
        LookAlikes(check, "field", fields, _ => world.Fields.Select(x => x.Name));
        LookAlikes(check, "route", routes, _ => world.Routes.Select(x => x.Name));
        LookAlikes(check, "foreman", foremen, _ => world.Foremen.Select(x => x.Name));
        return new WellImportOutcome(check, ready);
    }

    /// <summary>Points out a new name one letter from another of its kind: one already here, or one new earlier in the file.</summary>
    private static void LookAlikes(WellImportCheckDto check, string kind, NewNames names, Func<string, IEnumerable<string>> existing)
    {
        for (var i = 0; i < names.InOrder.Count; i++)
        {
            var (scope, name) = names.InOrder[i];
            var others = existing(scope).Concat(names.InOrder.Take(i).Where(x => NoCase.Equals(x.Scope, scope)).Select(x => x.Name));
            foreach (var other in others.Where(x => OneLetterApart(name, x.Trim())))
            {
                check.LookAlikes.Add($"\"{name}\" is one letter from \"{other.Trim()}\". If they are the same {kind}, correct the file.");
            }
        }
    }

    /// <summary>One letter added, dropped or changed, without regard to case. Names of two letters or fewer are never alike.</summary>
    public static bool OneLetterApart(string a, string b)
    {
        if (a.Length <= 2 || b.Length <= 2 || Math.Abs(a.Length - b.Length) > 1)
        {
            return false;
        }

        a = a.ToUpperInvariant();
        b = b.ToUpperInvariant();
        if (a == b)
        {
            return false;
        }

        var (shorter, longer) = a.Length <= b.Length ? (a, b) : (b, a);
        var i = 0;
        while (i < shorter.Length && shorter[i] == longer[i])
        {
            i++;
        }

        // Past the first difference the rest must match: after skipping one letter of the longer, or one of each.
        return shorter.Length == longer.Length ? shorter[(i + 1)..] == longer[(i + 1)..] : shorter[i..] == longer[(i + 1)..];
    }
}
