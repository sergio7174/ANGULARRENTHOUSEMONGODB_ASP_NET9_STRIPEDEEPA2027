// backend_dotnet9/Program.cs
using System.Text.Json.Serialization;
using backend_dotnet9;
using backend_dotnet9.Controllers;
using backend_dotnet9.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using MongoDB.Driver;

// Load .env file if present in the project directory
var envFilePath = Path.Combine(Directory.GetCurrentDirectory(), ".env");
if (File.Exists(envFilePath))
{
    foreach (var rawLine in File.ReadAllLines(envFilePath))
    {
        var line = rawLine.Trim();
        if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
        {
            continue;
        }

        var separatorIndex = line.IndexOf('=');
        if (separatorIndex <= 0)
        {
            continue;
        }

        var key = line[..separatorIndex].Trim();
        var value = line[(separatorIndex + 1)..].Trim().Trim('"').Trim('\'');
        Environment.SetEnvironmentVariable(key, value);
    }
}

var builder = WebApplication.CreateBuilder(args);

var uploadsPath = Path.Combine(builder.Environment.ContentRootPath, "uploads");
Directory.CreateDirectory(uploadsPath);

var mongoConnectionString =
    Environment.GetEnvironmentVariable("MONGODB_URI")
    ?? builder.Configuration["MongoSettings:ConnectionString"]
    ?? "mongodb://127.0.0.1:27017";

var mongoDatabaseName =
    Environment.GetEnvironmentVariable("MONGO_DB_NAME")
    ?? builder.Configuration["MongoSettings:DatabaseName"]
    ?? "houserenting";

var rawPort =
    Environment.GetEnvironmentVariable("PORT")
    ?? builder.Configuration["ServerSettings:Port"];

var port = int.TryParse(rawPort, out var parsedPort) && parsedPort > 0
    ? parsedPort
    : 5000;

var listenUrl = $"http://0.0.0.0:{port}";

var jwtIssuer = JwtConfiguration.ResolveIssuer(builder.Configuration);
var jwtAudience = JwtConfiguration.ResolveAudience(builder.Configuration);
var signingKey = JwtConfiguration.CreateSigningKey(builder.Configuration);

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = signingKey,
            ValidateIssuer = !string.IsNullOrWhiteSpace(jwtIssuer),
            ValidIssuer = jwtIssuer,
            ValidateAudience = !string.IsNullOrWhiteSpace(jwtAudience),
            ValidAudience = jwtAudience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromSeconds(30),
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddSingleton<IMongoClient>(_ => new MongoClient(mongoConnectionString));
builder.Services.AddSingleton(sp =>
{
    var client = sp.GetRequiredService<IMongoClient>();
    var db = client.GetDatabase(mongoDatabaseName);
    db.RunCommand<MongoDB.Bson.BsonDocument>(new MongoDB.Bson.BsonDocument("ping", 1));
    Console.WriteLine($"[.NET 9] Connected to MongoDB database: '{mongoDatabaseName}'");
    return db;
});
builder.Services.AddSingleton<MongoDbService>();
builder.Services.AddSingleton<TokenService>();

// Agent collections, HTTP gateway, and service
builder.Services.Configure<PythonAgentOptions>(
    builder.Configuration.GetSection(PythonAgentOptions.SectionName));

builder.Services.AddHttpClient<IPythonAgentGateway, HttpPythonAgentGateway>((sp, client) =>
{
    var opts = sp.GetRequiredService<IOptions<PythonAgentOptions>>().Value;
    var envBaseUrl = Environment.GetEnvironmentVariable("PYTHON_AGENT_URL");
    var baseUrl = !string.IsNullOrWhiteSpace(envBaseUrl) ? envBaseUrl : opts.BaseUrl;
    var internalKey =
        Environment.GetEnvironmentVariable("AGENT_INTERNAL_API_KEY")
        ?? Environment.GetEnvironmentVariable("AGENT_INTERNAL_KEY")
        ?? opts.InternalKey;

    client.BaseAddress = new Uri(baseUrl.TrimEnd('/'));
    client.Timeout = TimeSpan.FromSeconds(opts.TimeoutSeconds > 0 ? opts.TimeoutSeconds : 60);

    if (!string.IsNullOrWhiteSpace(internalKey))
    {
        client.DefaultRequestHeaders.Add("X-Agent-Internal-Key", internalKey.Trim());
    }
});

builder.Services.AddSingleton(sp =>
{
    var db = sp.GetRequiredService<IMongoDatabase>();
    return db.GetCollection<AgentRunDocument>("agentruns");
});

builder.Services.AddSingleton(sp =>
{
    var db = sp.GetRequiredService<IMongoDatabase>();
    return db.GetCollection<AgentApprovalDocument>("agentapprovals");
});

builder.Services.AddScoped<IAgentService, AgentService>();

// Exception mapping for AgentController (400 / 403 / 404)
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<AgentExceptionHandler>();

// CORS configured for Angular 18 (:4200) and Next.js (:3000)
var corsOrigins = (Environment.GetEnvironmentVariable("CORS_ORIGINS") ?? "")
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

var allowedOrigins = corsOrigins.Length > 0
    ? corsOrigins
    :
    [
        "http://localhost:4200",
        "http://127.0.0.1:4200",
        "http://localhost:3000",
        "http://127.0.0.1:3000",
    ];

builder.Services.AddCors(options =>
{
    options.AddPolicy("RentHouseCors", policy =>
    {
        policy.WithOrigins(allowedOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    });

var app = builder.Build();

var mongoDatabase = app.Services.GetRequiredService<IMongoDatabase>();
mongoDatabase.RunCommand<MongoDB.Bson.BsonDocument>(new MongoDB.Bson.BsonDocument("ping", 1));
Console.WriteLine($"[.NET 9] MongoDB connection verified on database: '{mongoDatabase.DatabaseNamespace.DatabaseName}'");

app.UseExceptionHandler();

app.UseCors("RentHouseCors");

app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(uploadsPath),
    RequestPath = "/uploads"
});

app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/health", async (IMongoDatabase db) =>
{
    await db.RunCommandAsync<MongoDB.Bson.BsonDocument>(new MongoDB.Bson.BsonDocument("ping", 1));
    Console.WriteLine($"[.NET 9] Health check OK -> MongoDB database '{db.DatabaseNamespace.DatabaseName}'");
    return Results.Ok(new
    {
        status = "ok",
        database = "mongodb",
        connected = true,
        dbName = db.DatabaseNamespace.DatabaseName,
        port
    });
});

app.MapControllers();

Console.WriteLine($"[.NET 9] Backend API is running in port: {port} ({listenUrl})");
app.Run(listenUrl);

// dotnet build
// dotnet run
// dotnet run -p:EnableProjectDataOnBuild=false