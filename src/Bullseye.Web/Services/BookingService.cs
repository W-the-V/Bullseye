using Bullseye.Web.Data;
using Bullseye.Web.Domain;
using Microsoft.EntityFrameworkCore;

namespace Bullseye.Web.Services;

public record ServiceInfo(string Name, string Description, decimal Price, string Icon);

public record BookingDay(DateOnly Day, IReadOnlyList<int> FreeHours);

public class BookingService(ApplicationDbContext db)
{
    public const int MaxUpcoming = 3;
    private const int DaysAhead = 21;
    private const int FirstHour = 10;
    private const int LastHour = 17;

    public static readonly IReadOnlyDictionary<WorkshopService, ServiceInfo> Services = new Dictionary<WorkshopService, ServiceInfo>
    {
        [WorkshopService.Tuning] = new("Bow tuning", "We set brace height, nocking point and rest, then check the result on paper.", 35m, "bi-sliders"),
        [WorkshopService.Restringing] = new("New string", "A string made to your bow’s length and fitted, with a peep or kisser if you like.", 25m, "bi-bezier2"),
        [WorkshopService.Fitting] = new("Bow fitting", "We measure your draw, watch you shoot, and suggest a bow and arrows that suit you.", 0m, "bi-rulers"),
        [WorkshopService.Lesson] = new("First lesson", "One hour on the range with a coach. We lend you everything you need.", 45m, "bi-bullseye"),
    };

    public static string FormatHour(int hour) => new TimeOnly(hour, 0).ToString("h:mm tt", StoreCurrency.Culture);

    private static bool IsHoliday(DateOnly day) => (day.Month, day.Day) is (1, 1) or (7, 4) or (12, 24) or (12, 25) or (12, 26) or (12, 31);

    /// <summary>The workshop opens Tuesday to Saturday, except on holidays. Booking starts the day after tomorrow.</summary>
    public static bool IsOpen(DateOnly day, DateOnly today) =>
        day > today.AddDays(1) && day <= today.AddDays(DaysAhead)
        && day.DayOfWeek is not (DayOfWeek.Sunday or DayOfWeek.Monday) && !IsHoliday(day);

    public async Task<IReadOnlyList<BookingDay>> GetFreeAsync(DateOnly today, CancellationToken ct = default)
    {
        var last = today.AddDays(DaysAhead);
        var taken = (await db.Bookings.Where(b => b.Day > today && b.Day <= last)
            .Select(b => new { b.Day, b.Hour }).ToListAsync(ct)).Select(b => (b.Day, b.Hour)).ToHashSet();
        return Enumerable.Range(1, DaysAhead).Select(today.AddDays).Where(d => IsOpen(d, today))
            .Select(day => new BookingDay(day, Enumerable.Range(FirstHour, LastHour - FirstHour)
                .Where(hour => !taken.Contains((day, hour))).ToList()))
            .ToList();
    }

    public async Task<IReadOnlyList<Booking>> GetUpcomingAsync(string userId, DateOnly today, CancellationToken ct = default) =>
        await db.Bookings.AsNoTracking().Where(b => b.UserId == userId && b.Day >= today)
            .OrderBy(b => b.Day).ThenBy(b => b.Hour).ToListAsync(ct);

    /// <summary>Null when booked, otherwise what is wrong.</summary>
    public async Task<string?> BookAsync(
        string userId, WorkshopService service, DateOnly day, int hour, string? notes, DateOnly today)
    {
        if (!Services.ContainsKey(service) || !IsOpen(day, today) || hour is < FirstHour or >= LastHour)
        {
            return "Choose one of the times shown.";
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        await db.LockUserAsync(userId);
        if (await db.Bookings.CountAsync(b => b.UserId == userId && b.Day >= today) >= MaxUpcoming)
        {
            return $"You can have {MaxUpcoming} upcoming appointments. Cancel one first.";
        }

        var booking = new Booking { UserId = userId, Service = service, Day = day, Hour = hour, Notes = notes };
        db.Bookings.Add(booking);
        try
        {
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
            return null;
        }
        catch (DbUpdateException)
        {
            db.Entry(booking).State = EntityState.Detached;
            if (await db.Bookings.AnyAsync(b => b.Day == day && b.Hour == hour))
            {
                return "Someone just took that time. Choose another.";
            }

            throw;
        }
    }

    public async Task<bool> CancelAsync(int id, string? userId) =>
        await db.Bookings.Where(b => b.Id == id && (userId == null || b.UserId == userId)).ExecuteDeleteAsync() == 1;
}
