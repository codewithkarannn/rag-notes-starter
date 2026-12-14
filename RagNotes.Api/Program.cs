using System.ClientModel;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.SemanticKernel;
using OpenAI;
using Qdrant.Client;
using RagNotes.Api.Data;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

var qdrantHost = builder.Configuration["Qdrant:Host"] ?? "localhost";
var qdrantApiKey = builder.Configuration["Qdrant:ApiKey"];

var openRouterApiKey = builder.Configuration["OpenRouter:ApiKey"]
                       ?? throw new InvalidOperationException("OpenRouter:ApiKey is missing from user secrets.");

// Create an OpenAI SDK client pointed at OpenRouter
var openRouterClient = new OpenAIClient(
    credential: new ApiKeyCredential(openRouterApiKey),
    options: new OpenAIClientOptions
    {
        Endpoint = new Uri("https://openrouter.ai/api/v1")
    });


builder.Services.AddOpenAITextEmbeddingGeneration(
    modelId: "openai/text-embedding-3-small",
    openAIClient: openRouterClient
);
builder.Services.AddOpenAIChatCompletion(
    modelId: "openai/gpt-4o-mini", // Fast, inexpensive, and strong at following grounding rules
    openAIClient: openRouterClient
);

builder.Services.AddSingleton(_ => string.IsNullOrEmpty(qdrantApiKey)
    ? new QdrantClient(host: qdrantHost, port: 6334)
    : new QdrantClient(host: qdrantHost, port: 6334, https: true, apiKey: qdrantApiKey));

builder.Services.AddCors(options =>
    {
        options.AddPolicy("AngulrDev", policy =>
            policy.WithOrigins("http://localhost:4200")
                .AllowAnyHeader()
                .AllowAnyMethod());
    }
);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddFixedWindowLimiter("AskLimit", limiter =>
    {
        limiter.PermitLimit = 1; // Max 5 requests per minute
        limiter.Window = TimeSpan.FromMinutes(1);
    });
});
var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    db.Database.EnsureCreated();
}
app.UseCors("AngulrDev");
app.UseRateLimiter();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.UseAuthorization();
app.MapControllers();

app.Run();