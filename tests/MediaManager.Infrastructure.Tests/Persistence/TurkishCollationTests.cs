using MediaManager.Infrastructure.Persistence.Sqlite;
using MediaManager.Testing;
using Microsoft.EntityFrameworkCore;

namespace MediaManager.Infrastructure.Tests.Persistence;

/// <summary>ADR-0021: MM_TR collation Türk alfabesine göre, büyük/küçük harf duyarsız sıralar.</summary>
public sealed class TurkishCollationTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // Türk alfabesi: a b c ç d e f g ğ h ı i j k l m n o ö p r s ş t u ü v y z
    private static readonly string[] ExpectedOrder =
    [
        "cam", "Çay", "dağ", "Değirmen", "ılık", "Işık", "istanbul", "İzmir", "ok", "Ördek", "sabun", "Şeker", "uzak", "Üzüm",
    ];

    [Fact]
    public void Compare_follows_turkish_alphabet()
    {
        var shuffled = ExpectedOrder.Reverse().ToList();

        shuffled.Sort(TurkishCollation.Compare);

        Assert.Equal(ExpectedOrder, shuffled);
    }

    [Theory]
    [InlineData("IŞIK", "ışık")]
    [InlineData("İSTANBUL", "istanbul")]
    [InlineData("ŞEKER", "şeker")]
    public void Compare_is_case_insensitive_with_turkish_casing(string upper, string lower) =>
        Assert.Equal(0, TurkishCollation.Compare(upper, lower));

    [Fact]
    public void Dotted_and_dotless_i_are_distinct_letters() =>
        Assert.NotEqual(0, TurkishCollation.Compare("ılık", "ilik"));

    [Fact]
    public async Task Sqlite_orders_with_mm_tr_collation()
    {
        using var database = await TestDatabase.CreateAsync(migrate: false);
        await using var context = database.CreateContext();
        await context.Database.OpenConnectionAsync(Ct);
        var connection = context.Database.GetDbConnection();

        await using (var create = connection.CreateCommand())
        {
            create.CommandText = "CREATE TABLE Word (Text TEXT NOT NULL);";
            await create.ExecuteNonQueryAsync(Ct);
        }

        foreach (var word in ExpectedOrder.Reverse())
        {
            await using var insert = connection.CreateCommand();
            insert.CommandText = "INSERT INTO Word (Text) VALUES ($text);";
            var parameter = insert.CreateParameter();
            parameter.ParameterName = "$text";
            parameter.Value = word;
            insert.Parameters.Add(parameter);
            await insert.ExecuteNonQueryAsync(Ct);
        }

        var ordered = new List<string>();
        await using (var select = connection.CreateCommand())
        {
            select.CommandText = $"SELECT Text FROM Word ORDER BY Text COLLATE {TurkishCollation.Name};";
            await using var reader = await select.ExecuteReaderAsync(Ct);
            while (await reader.ReadAsync(Ct))
            {
                ordered.Add(reader.GetString(0));
            }
        }

        Assert.Equal(ExpectedOrder, ordered);
    }
}
