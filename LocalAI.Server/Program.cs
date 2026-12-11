using LocalAI.Core.Formats;
using LocalAI.Core.Inference;
using LocalAI.Core.Tools;
using LocalAI.Models.Gemma;
using LocalAI.Models.Llama;
using LocalAI.Models.Phi;
using LocalAI.Models.Qwen;
using LocalAI.Models.SmolLM;
using LocalAI.Server.Data;
using LocalAI.Server.Data.Repositories;
using LocalAI.Server.Endpoints;
using LocalAI.Server.Inference;
using LocalAI.Server.Markdown;
using LocalAI.Server.OpenAi;

namespace LocalAI.Server
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            var dataDirectory = Path.GetFullPath(builder.Configuration.GetValue("LocalAI:DataDirectory", "App_Data")!,
                builder.Environment.ContentRootPath);
            Directory.CreateDirectory(dataDirectory);

            var dbFactory = Database.Open(Path.Combine(dataDirectory, "LocalAI.db"));
            builder.Services.AddSingleton(dbFactory);
            builder.Services.AddSingleton<SystemPromptRepository>();
            builder.Services.AddSingleton<CompactionPromptRepository>();
            builder.Services.AddSingleton<ModelProfileRepository>();
            builder.Services.AddSingleton<SettingRepository>();

            //The model families this server can run; their prompt formats and tool syntaxes are stored by name.
            builder.Services.AddSingleton(new FormatRegistry()
                .Add(QwenFamily.Instance)
                .Add(PhiFamily.Instance)
                .Add(LlamaFamily.Instance)
                .Add(GemmaFamily.Instance)
                .Add(SmolLMFamily.Instance));

            builder.Services.AddSingleton(sp => new ModelLocator(Path.Combine(dataDirectory, "Prepared"),
                sp.GetRequiredService<ILogger<ModelLocator>>()));
            builder.Services.AddSingleton<ModelManager>();
            builder.Services.AddSingleton(sp => new GenerationEngine(sp.GetRequiredService<ILogger<GenerationEngine>>()));
            builder.Services.AddSingleton(sp => new ChatRunner(sp.GetRequiredService<GenerationEngine>(), sp.GetRequiredService<ILogger<ChatRunner>>()));
            builder.Services.AddSingleton<ChatService>();
            builder.Services.AddSingleton<MarkdownRenderer>();
            builder.Services.AddSingleton(sp =>
            {
                var settings = sp.GetRequiredService<SettingRepository>();
                var defaultRoot = Path.Combine(dataDirectory, "Workspace");
                return new BuiltInTools(() => new BuiltInToolOptions
                {
                    Root = settings.Get("ToolWorkspaceRoot") is { Length: > 0 } root && !string.IsNullOrWhiteSpace(root) ? root : defaultRoot,
                    MaxReadBytes = settings.GetInt("ToolMaxReadBytes", 65536),
                    MaxResults = settings.GetInt("ToolMaxResults", 200)
                }, sp.GetRequiredService<ILogger<BuiltInTools>>());
            });

            builder.Services.ConfigureHttpJsonOptions(options => ApiJson.Configure(options.SerializerOptions));
            builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

            var app = builder.Build();

            app.UseCors();
            app.UseDefaultFiles();
            app.UseStaticFiles();

            app.MapOpenAiEndpoints();
            app.MapAdminEndpoints();

            app.Run();
        }
    }
}
