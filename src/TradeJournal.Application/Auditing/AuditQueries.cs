using FluentValidation;
using TradeJournal.Application.Authorization;
using TradeJournal.Application.Messaging;
using TradeJournal.Domain.Auditing;
using TradeJournal.Domain.Users;

namespace TradeJournal.Application.Auditing;

/// <summary>Admin only: audit rows matching the filter, newest first, paged (page index starts at 0).</summary>
[RequiresRole(Roles.Admin)]
public sealed record GetAuditEntriesQuery(AuditEntryFilter Filter, int PageIndex = 0, int PageSize = 25) : IRequest<PagedResult<AuditEntryDto>>;

public sealed class GetAuditEntriesValidator : AbstractValidator<GetAuditEntriesQuery>
{
    public const int MaxPageSize = 200;

    public GetAuditEntriesValidator()
    {
        RuleFor(q => q.Filter).NotNull();
        RuleFor(q => q.PageIndex).GreaterThanOrEqualTo(0);
        RuleFor(q => q.PageSize).InclusiveBetween(1, MaxPageSize);
        RuleFor(q => q)
            .Must(q => (long)q.PageIndex * q.PageSize <= int.MaxValue)
            .OverridePropertyName(nameof(GetAuditEntriesQuery.PageIndex))
            .WithMessage("The page index is too large.")
            .When(q => q.PageIndex >= 0 && q.PageSize > 0);
        RuleFor(q => q.Filter)
            .Must(f => f.FromUtc is null || f.ToUtc is null || f.FromUtc <= f.ToUtc)
            .WithMessage("The start date must be before the end date.")
            .When(q => q.Filter is not null);
    }
}

public sealed class GetAuditEntriesHandler(IAuditQueryService audit, AuditRedactor redactor)
    : IRequestHandler<GetAuditEntriesQuery, PagedResult<AuditEntryDto>>
{
    public async Task<PagedResult<AuditEntryDto>> Handle(GetAuditEntriesQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var page = await audit.QueryAsync(request.Filter, request.PageIndex, request.PageSize, cancellationToken).ConfigureAwait(false);
        var items = await redactor.ToDtosAsync(page.Items, cancellationToken).ConfigureAwait(false);
        return new PagedResult<AuditEntryDto>(items, page.TotalCount, page.PageIndex, page.PageSize);
    }
}

/// <summary>Admin only: one audit row, redacted like the list.</summary>
[RequiresRole(Roles.Admin)]
public sealed record GetAuditEntryQuery(long Id) : IRequest<AuditEntryDto?>;

public sealed class GetAuditEntryHandler(IAuditQueryService audit, AuditRedactor redactor)
    : IRequestHandler<GetAuditEntryQuery, AuditEntryDto?>
{
    public async Task<AuditEntryDto?> Handle(GetAuditEntryQuery request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var entry = await audit.GetAsync(request.Id, cancellationToken).ConfigureAwait(false);
        if (entry is null)
        {
            return null;
        }

        var dtos = await redactor.ToDtosAsync([entry], cancellationToken).ConfigureAwait(false);
        return dtos[0];
    }
}

/// <summary>Admin only: the entity types present in the audit trail, for the filter dropdown.</summary>
[RequiresRole(Roles.Admin)]
public sealed record GetAuditEntityTypesQuery : IRequest<IReadOnlyList<string>>;

public sealed class GetAuditEntityTypesHandler(IAuditQueryService audit) : IRequestHandler<GetAuditEntityTypesQuery, IReadOnlyList<string>>
{
    public Task<IReadOnlyList<string>> Handle(GetAuditEntityTypesQuery request, CancellationToken cancellationToken) =>
        audit.GetEntityTypesAsync(cancellationToken);
}

public static class AuditActions
{
    public static IReadOnlyList<AuditAction> All { get; } = Enum.GetValues<AuditAction>();
}
