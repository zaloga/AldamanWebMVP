using Aldaman.Integrations.Email.Options;
using Aldaman.Services.Constants;
using Aldaman.Integrations.Email.Services;
using Aldaman.Persistence.Context;
using Aldaman.Persistence.Entities;
using Aldaman.Persistence.Enums;
using Aldaman.Services.Dtos.ContactMessage;
using Aldaman.Services.Dtos.General;
using Aldaman.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Aldaman.Services.Services;

public sealed class ContactService : IContactService
{
    private AppDbContext Context { get; }
    private IEmailService EmailService { get; }
    private EmailOptions EmailOptions { get; }

    public ContactService(
        AppDbContext context,
        IEmailService emailService,
        IOptions<EmailOptions> emailOptions)
    {
        Context = context;
        EmailService = emailService;
        EmailOptions = emailOptions.Value;
    }

    public async Task<PagedResultDto<ContactMessageDto>> GetPagedMessagesAsync(PaginationQuery query, bool filterDeleted = false, CancellationToken ct = default)
    {
        var dbQuery = filterDeleted
            ? Context.ContactMessages.IgnoreQueryFilters().AsNoTracking().Where(p => p.IsDeleted)
            : Context.ContactMessages.AsNoTracking();

        // Filtering
        if (!string.IsNullOrWhiteSpace(query.SearchTerm))
        {
            dbQuery = dbQuery.Where(p => p.EmailOrPhone.Contains(query.SearchTerm) || p.Message.Contains(query.SearchTerm));
        }

        // Sorting
        IOrderedQueryable<ContactMessageEntity> orderedQuery = query.SortBy switch
        {
            SortByConstants.Status => filterDeleted
                ? (query.SortDescending
                    ? dbQuery.OrderByDescending(p => p.DeletedAtUtc).ThenByDescending(p => p.CreatedAtUtc)
                    : dbQuery.OrderBy(p => p.DeletedAtUtc).ThenBy(p => p.CreatedAtUtc))
                : (query.SortDescending
                    ? dbQuery.OrderByDescending(p => p.State).ThenByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.SentAtUtc)
                    : dbQuery.OrderBy(p => p.State).ThenBy(p => p.CreatedAtUtc).ThenBy(p => p.SentAtUtc)),
            SortByConstants.Sender => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.EmailOrPhone)
                : dbQuery.OrderBy(p => p.EmailOrPhone),
            SortByConstants.Subject => query.SortDescending
                ? dbQuery.OrderByDescending(p => p.Subject).ThenByDescending(p => p.Message)
                : dbQuery.OrderBy(p => p.Subject).ThenBy(p => p.Message),
            SortByConstants.CreatedAt => query.SortDescending ? dbQuery.OrderByDescending(p => p.CreatedAtUtc) : dbQuery.OrderBy(p => p.CreatedAtUtc),
            SortByConstants.State => query.SortDescending ? dbQuery.OrderByDescending(p => p.State) : dbQuery.OrderBy(p => p.State),
            SortByConstants.DeletedAt => query.SortDescending ? dbQuery.OrderByDescending(p => p.DeletedAtUtc) : dbQuery.OrderBy(p => p.DeletedAtUtc),
            _ => filterDeleted
                ? dbQuery.OrderByDescending(p => p.DeletedAtUtc).ThenByDescending(p => p.CreatedAtUtc)
                : dbQuery.OrderByDescending(p => p.State).ThenByDescending(p => p.CreatedAtUtc).ThenByDescending(p => p.SentAtUtc)
        };

        // Secondary fallback sorting
        if (filterDeleted)
        {
            if (query.SortBy != SortByConstants.DeletedAt && query.SortBy != SortByConstants.Status)
            {
                orderedQuery = orderedQuery.ThenByDescending(p => p.DeletedAtUtc);
            }
        }
        else
        {
            if (query.SortBy != SortByConstants.CreatedAt && query.SortBy != SortByConstants.Status)
            {
                orderedQuery = orderedQuery.ThenByDescending(p => p.CreatedAtUtc);
            }
        }

        // Deterministic tie-breaker
        orderedQuery = orderedQuery.ThenBy(p => p.Id);

        dbQuery = orderedQuery;

        var totalCount = await dbQuery.CountAsync(ct);
        var items = await dbQuery
            .Skip((query.Page - 1) * query.PageSize)
            .Take(query.PageSize)
            .Select(p => new ContactMessageDto
            {
                Id = p.Id,
                EmailOrPhone = p.EmailOrPhone,
                Subject = p.Subject,
                Message = p.Message,
                CreatedAtUtc = p.CreatedAtUtc,
                SentAtUtc = p.SentAtUtc,
                State = p.State,
                IsDeleted = p.IsDeleted,
                DeletedAtUtc = p.DeletedAtUtc
            })
            .ToListAsync(ct);

        return new PagedResultDto<ContactMessageDto>
        {
            Items = items,
            TotalCount = totalCount,
            Page = query.Page,
            PageSize = query.PageSize,
            IsDeleted = filterDeleted,
            SortBy = query.SortBy,
            SortDescending = query.SortDescending
        };
    }

    public async Task SubmitMessageAsync(ContactMessageDto dto, string clientIp, string userAgent, CancellationToken ct = default)
    {
        var entity = new ContactMessageEntity
        {
            EmailOrPhone = dto.EmailOrPhone,
            Subject = string.IsNullOrWhiteSpace(dto.Subject) ? "Kontakt z webu Aldaman" : dto.Subject,
            Message = dto.Message,
            ClientIp = clientIp,
            UserAgent = userAgent,
            State = ContactMessageState.Pending
        };

        Context.ContactMessages.Add(entity);
        await Context.SaveChangesAsync(ct);

        try
        { // TODO...
            string body = $"""
                <h3>New Contact Message</h3>
                <p><strong>Email/Phone:</strong> {entity.EmailOrPhone}</p>
                <p><strong>Subject:</strong> {entity.Subject}</p>
                <p><strong>Message:</strong></p>
                <p>{entity.Message.Replace("\n", "<br/>")}</p>
            """;

            await EmailService.SendEmailAsync(
                EmailOptions.AdminEmail,
                $"Contact Form: {entity.Subject}",
                body,
                isHtml: true,
                cancellationToken: ct);

            entity.State = ContactMessageState.Sent;
            entity.SentAtUtc = DateTime.UtcNow;
        }
        catch (Exception ex)
        {
            entity.State = ContactMessageState.Failed;
            entity.FailureReason = ex.Message;
            entity.SentAtUtc = DateTime.UtcNow;
        }

        await Context.SaveChangesAsync(ct);
    }

    public async Task MarkAsHandledAsync(Guid id, CancellationToken ct = default)
    {
        var message = await Context.ContactMessages.FindAsync([id], cancellationToken: ct);
        if (message != null)
        {
            message.State = ContactMessageState.Handled;
            await Context.SaveChangesAsync(ct);
        }
    }

    public async Task DeleteMessageAsync(Guid id, CancellationToken ct = default)
    {
        var message = await Context.ContactMessages.FindAsync([id], cancellationToken: ct);
        if (message != null)
        {
            message.IsDeleted = true;
            message.DeletedAtUtc = DateTime.UtcNow;
            await Context.SaveChangesAsync(ct);
        }
    }

    public async Task RestoreMessageAsync(Guid id, CancellationToken ct = default)
    {
        var message = await Context.ContactMessages.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == id, ct);
        if (message != null)
        {
            message.IsDeleted = false;
            message.DeletedAtUtc = null;
            message.DeletedByUserId = null;
            await Context.SaveChangesAsync(ct);
        }
    }

    public async Task HardDeleteMessageAsync(Guid id, CancellationToken ct = default)
    {
        var message = await Context.ContactMessages.IgnoreQueryFilters().FirstOrDefaultAsync(p => p.Id == id, ct);
        if (message != null)
        {
            Context.ContactMessages.Remove(message);
            await Context.SaveChangesAsync(ct);
        }
    }

    public async Task<ContactMessageDto?> GetMessageByIdAsync(Guid id, CancellationToken ct = default)
    {
        return await Context.ContactMessages
            .IgnoreQueryFilters()
            .AsNoTracking()
            .Where(p => p.Id == id)
            .Select(p => new ContactMessageDto
            {
                Id = p.Id,
                EmailOrPhone = p.EmailOrPhone,
                Subject = p.Subject,
                Message = p.Message,
                CreatedAtUtc = p.CreatedAtUtc,
                SentAtUtc = p.SentAtUtc,
                State = p.State,
                FailureReason = p.FailureReason,
                ClientIp = p.ClientIp,
                UserAgent = p.UserAgent,
                IsDeleted = p.IsDeleted,
                DeletedAtUtc = p.DeletedAtUtc
            })
            .FirstOrDefaultAsync(ct);
    }

    public async Task<IEnumerable<ContactMessageDto>> GetRecentMessagesAsync(int count = 5, CancellationToken ct = default)
    {
        return await Context.ContactMessages
            .AsNoTracking()
            .OrderByDescending(p => p.CreatedAtUtc)
            .Take(count)
            .Select(p => new ContactMessageDto
            {
                Id = p.Id,
                EmailOrPhone = p.EmailOrPhone,
                Subject = p.Subject,
                Message = p.Message,
                CreatedAtUtc = p.CreatedAtUtc,
                SentAtUtc = p.SentAtUtc,
                State = p.State
            })
            .ToListAsync(ct);
    }
}
