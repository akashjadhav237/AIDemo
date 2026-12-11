using AIApp.Business;
using AIApp.Business.AI.Agents;
using AIApp.Business.AI.Orchestration;
using AIApp.Business.AI.Routing;
using AIApp.Server;
using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

var builder = WebApplication.CreateBuilder(args);

var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
builder.Services.AddCors(options =>
    options.AddPolicy("WasmClient", policy =>
        policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod()));
builder.Services.AddScoped<IWeatherForecastService, WeatherForecastService>();
builder.Services.AddScoped<IChatService>(_ =>
    new ChatService(new AgentRunner(AgentFactory.CreateCoderAgent())));
//AI Agent 
// Model routing
builder.Services.AddSingleton<ModelRouter>();

// Discover skills
builder.Services.AddSingleton(sp =>
{
    var environment = sp.GetRequiredService<IWebHostEnvironment>();

    var skillsPath = Path.Combine(
        environment.ContentRootPath,
        "Business",
        "AI",
        "Skills");

    var finalPath = skillsPath.Replace("UI/Server/", "");
    if (!Directory.Exists(finalPath))
        throw new DirectoryNotFoundException(
            $"Skills directory not found: {skillsPath}");

    return new AgentSkillsProvider(skillsPath);
});

// One OpenAI-compatible chat client
builder.Services.AddSingleton<IChatClient>(sp =>
{
    var configuration =
        sp.GetRequiredService<IConfiguration>();

    return AgentFactory.CreateChatClient(configuration);
});

// One logical agent
builder.Services.AddSingleton<AIAgent>(sp => AgentFactory.CreateAgent(
    sp.GetRequiredService<IChatClient>(),
    sp.GetRequiredService<AgentSkillsProvider>(),
    sp.GetRequiredService<ILoggerFactory>(),
    sp));
builder.Services.AddSingleton<IAgentRunner>(sp =>
    new AgentRunner(sp.GetRequiredService<AIAgent>()));

// One orchestrator, shared model execution gate
builder.Services.AddSingleton<
    IChatOrchestrator,
    ChatOrchestrator>();
// End AI Agent
var app = builder.Build();

app.UseBlazorFrameworkFiles();
app.UseStaticFiles();
app.UseRouting();
app.UseCors("WasmClient");

app.MapApiEndpoints();

app.MapFallbackToFile("index.html");

app.Run();