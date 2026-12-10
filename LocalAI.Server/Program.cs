using LocalAI.Server.Data;
using LocalAI.Server.Data.Repositories;
using LocalAI.Server.Endpoints;
using LocalAI.Server.Inference;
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

            builder.Services.AddSingleton(sp => new ModelLocator(Path.Combine(dataDirectory, "Prepared"),
                sp.GetRequiredService<ILogger<ModelLocator>>()));
            builder.Services.AddSingleton<ModelManager>();
            builder.Services.AddSingleton<GenerationEngine>();
            builder.Services.AddSingleton<ChatService>();
            builder.Services.AddSingleton(sp => new BuiltInTools(sp.GetRequiredService<SettingRepository>(),
                Path.Combine(dataDirectory, "Workspace"), sp.GetRequiredService<ILogger<BuiltInTools>>()));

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
