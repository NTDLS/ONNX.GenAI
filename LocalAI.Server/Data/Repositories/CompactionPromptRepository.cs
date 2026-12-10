using LocalAI.Server.Data.Models;
using NTDLS.SqliteDapperWrapper;

namespace LocalAI.Server.Data.Repositories
{
    /// <summary>
    /// The prompts used to compact (summarize) conversations.
    /// </summary>
    public sealed class CompactionPromptRepository(SqliteManagedFactory dbFactory)
    {
        public List<CompactionPrompt> List()
            => dbFactory.Query<CompactionPrompt>(@"Scripts\CompactionPrompt\List.sql").ToList();

        public CompactionPrompt? Get(int id)
            => dbFactory.QuerySingleOrDefault<CompactionPrompt>(@"Scripts\CompactionPrompt\Get.sql", new { Id = id });

        public int Insert(CompactionPrompt prompt)
        {
            prompt.CreatedUtc = prompt.ModifiedUtc = DateTime.UtcNow;
            prompt.Id = dbFactory.ExecuteScalar<int>(@"Scripts\CompactionPrompt\Insert.sql", prompt);
            return prompt.Id;
        }

        public void Update(CompactionPrompt prompt)
        {
            prompt.ModifiedUtc = DateTime.UtcNow;
            dbFactory.Execute(@"Scripts\CompactionPrompt\Update.sql", prompt);
        }

        public void Delete(int id)
            => dbFactory.Execute(@"Scripts\CompactionPrompt\Delete.sql", new { Id = id });
    }
}
