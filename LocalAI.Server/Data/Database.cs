using Dapper;
using NTDLS.SqliteDapperWrapper;
using System.Data;
using System.Globalization;

namespace LocalAI.Server.Data
{
    /// <summary>
    /// Creates the <see cref="SqliteManagedFactory"/> for the application's database and keeps its schema current.
    /// All SQL lives in embedded scripts under Data\Repositories\Scripts.
    /// </summary>
    public static class Database
    {
        /// <summary>
        /// The schema steps, in order. Each script ends by setting PRAGMA user_version to its own number.
        /// To change the schema, append a step; never edit one that has shipped.
        /// </summary>
        private static readonly string[] Migrations =
        [
            @"Scripts\Schema\V001_Initial.sql",
            @"Scripts\Schema\V002_Seed.sql",
            @"Scripts\Schema\V003_ToolFormat.sql",
            @"Scripts\Schema\V004_Setting.sql",
            @"Scripts\Schema\V005_LlamaGemma.sql",
            @"Scripts\Schema\V006_Qwen4BSmolLM3.sql",
            @"Scripts\Schema\V007_SmolLM.sql",
            @"Scripts\Schema\V008_Gemma270MSmolLM.sql",
            @"Scripts\Schema\V009_ModelDescription.sql",
            @"Scripts\Schema\V010_ToolPaths.sql"
        ];

        static Database()
        {
            //Dates are stored as ISO-8601 text and are always UTC.
            SqlMapper.RemoveTypeMap(typeof(DateTime));
            SqlMapper.RemoveTypeMap(typeof(DateTime?));
            SqlMapper.AddTypeHandler(new UtcDateTimeHandler());
        }

        /// <summary>
        /// Creates the factory for the database file and applies any pending migrations.
        /// </summary>
        public static SqliteManagedFactory Open(string databasePath)
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(databasePath));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var factory = new SqliteManagedFactory($"Data Source={databasePath};Foreign Keys=True;Default Timeout=5");
            Migrate(factory);
            return factory;
        }

        private static void Migrate(SqliteManagedFactory factory)
        {
            var version = factory.ExecuteScalar<int>(@"Scripts\Schema\GetVersion.sql");

            for (int step = version; step < Migrations.Length; step++)
            {
                factory.Ephemeral(connection =>
                {
                    using var transaction = connection.BeginTransaction();
                    connection.Execute(Migrations[step]);
                    transaction.Commit();
                });
            }
        }

        private sealed class UtcDateTimeHandler : SqlMapper.TypeHandler<DateTime>
        {
            public override void SetValue(IDbDataParameter parameter, DateTime value)
            {
                var utc = value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : value;
                parameter.DbType = DbType.String;
                parameter.Value = utc.ToString("yyyy-MM-dd HH:mm:ss.fffffff", CultureInfo.InvariantCulture);
            }

            public override DateTime Parse(object value)
            {
                var parsed = value switch
                {
                    DateTime dt => dt,
                    string text => DateTime.Parse(text, CultureInfo.InvariantCulture,
                        DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
                    _ => Convert.ToDateTime(value, CultureInfo.InvariantCulture)
                };
                return DateTime.SpecifyKind(parsed, DateTimeKind.Utc);
            }
        }
    }
}
