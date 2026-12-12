using System;
using System.Collections.Generic;
using System.Linq;
using Volo.Abp;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Domain.Entities.Auditing;
using Volo.Abp.MultiTenancy;
using WellheadDynamics.WellStrap.Production;

namespace WellheadDynamics.WellStrap.Wells;

/// <summary>
/// A producing or injecting interval in a wellbore. Its status, class, lift, battery and the
/// people responsible are kept as dated assignments; it always has at least one.
/// </summary>
public class Completion : FullAuditedAggregateRoot<Guid>, IMultiTenant
{
    private readonly List<CompletionAssignment> _assignments = new();
    private readonly List<CompletionInterest> _interests = new();

    public Guid? TenantId { get; private set; }

    public Guid WellId { get; private set; }

    public Guid WellboreId { get; private set; }

    /// <summary>1, 2, 3 within the wellbore.</summary>
    public int Number { get; private set; }

    public string? Name { get; set; }

    public Guid? FieldId { get; internal set; }

    public string? RegulatoryId { get; set; }

    public string? RegulatoryLeaseName { get; set; }

    public string? RegulatoryWellNumber { get; set; }

    /// <summary>Fractions from 0 to 1.</summary>
    public decimal? WorkingInterest { get; private set; }

    public decimal? NetOilInterest { get; private set; }

    public decimal? NetGasInterest { get; private set; }

    /// <summary>Degrees API.</summary>
    public decimal? OilGravity { get; set; }

    public decimal? WaterSpecificGravity { get; set; }

    public decimal? GasSpecificGravity { get; set; }

    public string? AuxId1 { get; set; }

    public string? AuxId2 { get; set; }

    public string? Comments { get; set; }

    public IReadOnlyCollection<CompletionAssignment> Assignments => _assignments;

    /// <summary>The completion's interests by date. It may have none.</summary>
    public IReadOnlyCollection<CompletionInterest> Interests => _interests;

    /// <summary>The assignment with the latest effective date.</summary>
    public CompletionAssignment Current => _assignments.OrderByDescending(x => x.EffectiveDate).First();

    protected Completion()
    {
    }

    /// <summary>Use <see cref="CompletionManager"/>, which numbers the completion and checks what it refers to.</summary>
    internal Completion(Guid id, Guid wellId, Guid wellboreId, int number, Guid? tenantId)
        : base(id)
    {
        TenantId = tenantId;
        WellId = wellId;
        WellboreId = wellboreId;
        Number = number;
    }

    public void SetInterests(decimal? working, decimal? netOil, decimal? netGas)
    {
        foreach (var value in new[] { working, netOil, netGas })
        {
            if (value is < 0 or > 1)
            {
                throw new BusinessException(WellStrapDomainErrorCodes.Completions.InterestOutOfRange);
            }
        }

        WorkingInterest = working;
        NetOilInterest = netOil;
        NetGasInterest = netGas;
    }

    /// <summary>The completion's interests from a day onwards. The entry before it applies up to the day before.</summary>
    public CompletionInterest RecordInterest(Guid id, DateOnly effectiveDate, Interests values, string? comments, DateOnly today)
    {
        CheckInterest(effectiveDate, values, today, exceptId: null);
        var entry = new CompletionInterest(id, Id, effectiveDate, values, comments, TenantId);
        _interests.Add(entry);
        return entry;
    }

    /// <summary>Puts an entry right. Its date may move anywhere that is free: the dates decide the order.</summary>
    public void CorrectInterest(Guid entryId, DateOnly effectiveDate, Interests values, string? comments, DateOnly today)
    {
        var entry = GetInterest(entryId);
        CheckInterest(effectiveDate, values, today, entryId);
        entry.Set(effectiveDate, values, comments);
    }

    public CompletionInterest GetInterest(Guid entryId) =>
        _interests.FirstOrDefault(x => x.Id == entryId) ?? throw new EntityNotFoundException(typeof(CompletionInterest), entryId);

    /// <summary>Takes an entry away. The last one may go too: the completion then has no interests.</summary>
    public void RemoveInterest(Guid entryId) => _interests.Remove(GetInterest(entryId));

    private void CheckInterest(DateOnly effectiveDate, Interests values, DateOnly today, Guid? exceptId)
    {
        if (new[] { values.Working, values.NetOil, values.NetGas }.Any(x => x is < 0 or > 1))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Completions.InterestOutOfRange);
        }

        if (effectiveDate > today)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Completions.InterestFutureDate);
        }

        if (_interests.Any(x => x.Id != exceptId && x.EffectiveDate == effectiveDate))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Completions.InterestDuplicateDate);
        }
    }

    internal CompletionAssignment RecordChange(Guid id, DateOnly effectiveDate, AssignmentValues values, DateOnly today)
    {
        CheckDate(effectiveDate, today, exceptId: null);
        var assignment = new CompletionAssignment(id, Id, effectiveDate, values, TenantId);
        _assignments.Add(assignment);
        return assignment;
    }

    internal void CorrectAssignment(Guid assignmentId, DateOnly effectiveDate, AssignmentValues values, DateOnly today)
    {
        var assignment = GetAssignment(assignmentId);
        CheckDate(effectiveDate, today, assignmentId);
        assignment.Set(effectiveDate, values);
    }

    public CompletionAssignment GetAssignment(Guid assignmentId)
    {
        return _assignments.FirstOrDefault(x => x.Id == assignmentId)
               ?? throw new EntityNotFoundException(typeof(CompletionAssignment), assignmentId);
    }

    public void RemoveAssignment(Guid assignmentId)
    {
        var assignment = GetAssignment(assignmentId);
        if (_assignments.Count == 1)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Completions.LastAssignment);
        }

        _assignments.Remove(assignment);
    }

    private void CheckDate(DateOnly effectiveDate, DateOnly today, Guid? exceptId)
    {
        if (effectiveDate > today)
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Completions.FutureEffectiveDate);
        }

        if (_assignments.Any(x => x.Id != exceptId && x.EffectiveDate == effectiveDate))
        {
            throw new BusinessException(WellStrapDomainErrorCodes.Completions.DuplicateEffectiveDate);
        }
    }
}
