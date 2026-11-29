using System.Text.Json;
using Npgsql;
using Xunit.Abstractions;

namespace EquipmentBorrowing.IntegrationTests.Fixtures;

internal static class DatabaseProbe
{
    public static async Task RejectedAsync(Scenario scenario, ITestOutputHelper output, string sql, string state, string constraint, params NpgsqlParameter[] parameters)
    {
        var before = await scenario.SnapshotAsync();
        PostgresException failure;
        await using (var connection = await scenario.OpenFreshAsync())
        {
            await using var command = new NpgsqlCommand(sql, connection);
            command.Parameters.AddRange(parameters);
            failure = await Assert.ThrowsAsync<PostgresException>(() => command.ExecuteNonQueryAsync());
        }
        var after = await scenario.SnapshotAsync();
        output.WriteLine("DATABASE " + JsonSerializer.Serialize(new
        {
            kind = "direct PostgreSQL rejected statement", expectedSqlState = state,
            observedSqlState = failure.SqlState, expectedConstraint = constraint,
            observedConstraint = failure.ConstraintName, before, after
        }));
        Assert.Equal(state, failure.SqlState);
        Assert.Equal(constraint, failure.ConstraintName);
        ApiCheck.Unchanged(before, after);
    }

    public static async Task InstallSecondInsertFaultAsync(ApiCheck api)
    {
        await api.SetupSqlAsync("""
            CREATE SEQUENCE lab6_fault_probe;
            CREATE FUNCTION lab6_fault() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
              IF NEW."StudentId" = (SELECT "Id" FROM "Students" WHERE "StudentNumber"='ST-400') THEN
                IF nextval('lab6_fault_probe')=2 THEN
                  IF NOT EXISTS(SELECT 1 FROM "Borrowings" WHERE "StudentId"=NEW."StudentId") THEN
                    RAISE EXCEPTION 'First write was not visible';
                  END IF;
                  PERFORM nextval('lab6_fault_probe');
                  RAISE EXCEPTION 'SENSITIVE-FAULT-MARKER after first INSERT';
                END IF;
              END IF;
              RETURN NEW;
            END $$;
            CREATE TRIGGER lab6_fault BEFORE INSERT ON "Borrowings" FOR EACH ROW EXECUTE FUNCTION lab6_fault();
            """);
    }

    public static Task RemoveFaultAsync(ApiCheck api) => api.SetupSqlAsync("""
        DROP TRIGGER lab6_fault ON "Borrowings";
        DROP FUNCTION lab6_fault();
        DROP SEQUENCE lab6_fault_probe;
        """);
}
