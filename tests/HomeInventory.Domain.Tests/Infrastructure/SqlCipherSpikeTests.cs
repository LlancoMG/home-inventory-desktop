using System.Text;
using Microsoft.Data.Sqlite;

namespace HomeInventory.Domain.Tests.Infrastructure;

public sealed class SqlCipherSpikeTests
{
    static SqlCipherSpikeTests()
    {
        SQLitePCL.Batteries_V2.Init();
    }

    [Fact]
    public void SqlCipher_EncryptsDatabaseAndSupportsFts5()
    {
        var database_path = Path.Combine(Path.GetTempPath(), $"home-inventory-{Guid.NewGuid():N}.db");
        const string password = "spike-password";

        try
        {
            var connection_string = new SqliteConnectionStringBuilder
            {
                DataSource = database_path,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Password = password
            }.ToString();

            using (var connection = new SqliteConnection(connection_string))
            {
                connection.Open();
                Execute(connection, "CREATE VIRTUAL TABLE items_search USING fts5(name, description, tokenize='unicode61 remove_diacritics 2');");
                Execute(connection, "INSERT INTO items_search(name, description) VALUES ('Leche entera', 'Alacena de la cocina');");

                using var command = connection.CreateCommand();
                command.CommandText = "SELECT name FROM items_search WHERE items_search MATCH $query;";
                command.Parameters.AddWithValue("$query", "leche");

                Assert.Equal("Leche entera", command.ExecuteScalar());
            }

            SqliteConnection.ClearAllPools();
            var header = File.ReadAllBytes(database_path).Take(15).ToArray();
            Assert.NotEqual("SQLite format 3", Encoding.ASCII.GetString(header));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (File.Exists(database_path))
            {
                File.Delete(database_path);
            }
        }
    }

    private static void Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
