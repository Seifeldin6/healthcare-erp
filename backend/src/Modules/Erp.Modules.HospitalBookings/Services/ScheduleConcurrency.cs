using System.Data.Common;
using Erp.Modules.HospitalBookings.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Erp.Modules.HospitalBookings.Services;

public static class ScheduleConcurrency
{
    // Serializes schedule changes for one doctor and UTC day (slot creation, unscheduled walk-ins) until the current
    // transaction ends, so check-then-insert overlap checks cannot interleave.
    public static async Task LockDoctorDaysAsync(HospitalBookingsDbContext db, Guid doctorUserId, IEnumerable<DateTimeOffset> instantsUtc, CancellationToken ct)
    {
        var bytes = doctorUserId.ToByteArray();
        var doctorKey = BitConverter.ToInt32(bytes, 0) ^ BitConverter.ToInt32(bytes, 4) ^ BitConverter.ToInt32(bytes, 8) ^ BitConverter.ToInt32(bytes, 12);

        // Every day from the first to the last instant is locked (a long range also contends with work on its middle days),
        // always in ascending order so two transactions spanning several days cannot deadlock.
        var days = instantsUtc.Select(i => DateOnly.FromDateTime(i.UtcDateTime)).ToList();
        if (days.Count == 0)
            return;

        for (var day = days.Min().DayNumber; day <= days.Max().DayNumber; day++)
            await db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({doctorKey}, {day})", ct);
    }

    // Issues the next queue number for a center, department and UTC day. The counter row is locked by the upsert until
    // the transaction ends, so concurrent bookings get distinct, increasing numbers; a new day starts after the highest
    // number already used that day.
    public static async Task<int> NextQueueNumberAsync(HospitalBookingsDbContext db, Guid hospitalCenterId, Guid departmentId, DateTimeOffset scheduledStartUtc, CancellationToken ct)
    {
        var day = DateOnly.FromDateTime(scheduledStartUtc.UtcDateTime);
        var dayStart = new DateTimeOffset(day.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);

        var connection = db.Database.GetDbConnection();
        if (connection.State != System.Data.ConnectionState.Open)
            await db.Database.OpenConnectionAsync(ct);

        await using var command = connection.CreateCommand();
        command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
        command.CommandText = """
            INSERT INTO hospital_bookings.queue_counters ("HospitalCenterId", "DepartmentId", "QueueDate", "LastNumber")
            VALUES (@center, @department, @day,
                (SELECT COALESCE(MAX(b."QueueNumber"), 0) FROM hospital_bookings.bookings b
                 WHERE b."HospitalCenterId" = @center AND b."DepartmentId" = @department
                   AND b."ScheduledStartUtc" >= @dayStart AND b."ScheduledStartUtc" < @dayEnd) + 1)
            ON CONFLICT ("HospitalCenterId", "DepartmentId", "QueueDate")
            DO UPDATE SET "LastNumber" = queue_counters."LastNumber" + 1
            RETURNING "LastNumber"
            """;
        AddParameter(command, "center", hospitalCenterId);
        AddParameter(command, "department", departmentId);
        AddParameter(command, "day", day);
        AddParameter(command, "dayStart", dayStart);
        AddParameter(command, "dayEnd", dayStart.AddDays(1));

        return Convert.ToInt32(await command.ExecuteScalarAsync(ct));
    }

    private static void AddParameter(DbCommand command, string name, object value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
