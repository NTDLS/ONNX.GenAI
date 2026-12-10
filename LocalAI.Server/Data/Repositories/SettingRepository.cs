using LocalAI.Server.Data.Models;
using NTDLS.SqliteDapperWrapper;

namespace LocalAI.Server.Data.Repositories
{
    /// <summary>
    /// Server-wide settings.
    /// </summary>
    public sealed class SettingRepository(SqliteManagedFactory dbFactory)
    {
        public List<Setting> List()
            => dbFactory.Query<Setting>(@"Scripts\Setting\List.sql").ToList();

        public string? Get(string name)
            => dbFactory.QuerySingleOrDefault<string>(@"Scripts\Setting\GetValue.sql", new { Name = name });

        public int GetInt(string name, int defaultValue)
            => int.TryParse(Get(name), out var value) ? value : defaultValue;

        /// <summary>Returns false when there is no such setting.</summary>
        public bool Update(string name, string value)
        {
            if (Get(name) == null) return false;
            dbFactory.Execute(@"Scripts\Setting\Update.sql", new { Name = name, Value = value });
            return true;
        }
    }
}
