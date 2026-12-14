using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.SemanticKernel.ChatCompletion;
using Microsoft.SemanticKernel.Embeddings;
using Microsoft.SemanticKernel.Text;
using Qdrant.Client;
using Qdrant.Client.Grpc;
using RagNotes.Api.Data;

namespace RagNotes.Api.Controllers;

[ApiController]
[Route("api/docs")]
public class DocsController(
    ITextEmbeddingGenerationService embeddingService,
    IChatCompletionService chatService,
    AppDbContext dbContext, 
    QdrantClient qdrantClient) : ControllerBase
{
    private const string CollectionName = "dev_notes";
    private const ulong VectorSize = 1536; // Must match openai/text-embedding-3-small
    private const long MaxFileSizeBytes = 512 * 1024; // 512 KB (~120,000 words max)
    private static readonly string[] AllowedExtensions = [".md", ".txt"];
    private const int DailyQuestionLimit = 15;
    
    [HttpPost("ingest")]
    public async Task<IActionResult> IngestMarkdown(IFormFile file, CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
            return BadRequest("Please upload a non-empty .md or .txt file.");

        if (file.Length > MaxFileSizeBytes)
            return BadRequest($"File exceeds the {MaxFileSizeBytes / 1024} KB limit.");

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (!AllowedExtensions.Contains(ext))
            return BadRequest("Only .md and .txt files are supported.");

        // 1. Read raw text from the uploaded file
        using var reader = new StreamReader(file.OpenReadStream());
        var content = await reader.ReadToEndAsync(cancellationToken);

        // 2. Split text into lines, then into overlapping chunks (~200 tokens per chunk, 40 tokens overlap)
        var lines = TextChunker.SplitMarkDownLines(content, maxTokensPerLine: 100);
        var chunks = TextChunker.SplitMarkdownParagraphs(
            lines,
            maxTokensPerParagraph: 200,
            overlapTokens: 40);

        if (chunks.Count == 0)
            return BadRequest("No readable text chunks found.");

        // 3. Ensure the Qdrant collection exists (idempotent check)
        var collections = await qdrantClient.ListCollectionsAsync(cancellationToken);
        if (!collections.Contains(CollectionName))
        {
            await qdrantClient.CreateCollectionAsync(
                collectionName: CollectionName,
                vectorsConfig: new VectorParams
                {
                    Size = VectorSize,
                    Distance = Distance.Cosine // Matches our CosineSimilarity lab!
                },
                cancellationToken: cancellationToken);
        }

        // 4. Generate embeddings for all chunks in a single batch call
        var embeddings = await embeddingService.GenerateEmbeddingsAsync(chunks, cancellationToken: cancellationToken);

        // 5. Pair each vector with its metadata payload as a Qdrant PointStruct
        var points = chunks.Select((chunkText, index) => new PointStruct
        {
            Id = Guid.NewGuid(),
            Vectors = embeddings[index].ToArray(),
            Payload =
            {
                ["fileName"] = file.FileName,
                ["chunkIndex"] = index,
                ["text"] = chunkText
            }
        }).ToList();

        // 6. Upsert points into Qdrant
        await qdrantClient.UpsertAsync(CollectionName, points, cancellationToken: cancellationToken);

        return Ok(new
        {
            Message = "File ingested successfully.",
            FileName = file.FileName,
            TotalChunksStored = points.Count,
            PreviewFirstChunk = chunks[0]
        });
    }
    
    [HttpPost("ask")]
    [EnableRateLimiting("AskLimit")]
    public async Task<IActionResult> AskQuestion( [FromBody] AskRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Question))
            return BadRequest("Question cannot be empty.");
        
        var clientIp = HttpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                       ?? HttpContext.Connection.RemoteIpAddress?.ToString()
                       ?? "unknown";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var quota = await dbContext.UserQuotas
            .FirstOrDefaultAsync(q => q.ClientKey == clientIp && q.UsageDate == today, cancellationToken);

        if (quota is not null && quota.QuestionsAsked >= DailyQuestionLimit)
        {
            return StatusCode(StatusCodes.Status429TooManyRequests, new
            {
                Message = $"Daily quota of {DailyQuestionLimit} questions reached. Resets at 00:00 UTC.",
                RemainingQuestions = 0
            });
        }


        // 1. Convert the user's question into a vector
        var questionEmbedding = await embeddingService.GenerateEmbeddingAsync(
            request.Question,
            cancellationToken: cancellationToken);

        // 2. Search Qdrant for the top 3 closest chunks above our similarity cutoff
        var searchResults = await qdrantClient.SearchAsync(
            collectionName: CollectionName,
            vector: questionEmbedding.ToArray(),
            limit: 3,
            scoreThreshold: 0.45f,
            cancellationToken: cancellationToken);

        // Guardrail: If nothing in the notes is relevant enough, refuse to guess
        if (searchResults.Count == 0)
        {
            return Ok(new
            {
                Answer = "I couldn't find anything relevant in your uploaded notes to answer that.",
                Sources = Array.Empty<object>()
            });
        }

        // 3. Build the grounded context block from Qdrant payloads
        var contextBuilder = new StringBuilder();
        var sources = new List<object>();

        foreach (var hit in searchResults)
        {
            var fileName = hit.Payload["fileName"].StringValue;
            var chunkIndex = hit.Payload["chunkIndex"].IntegerValue;
            var text = hit.Payload["text"].StringValue;

            contextBuilder.AppendLine($"--- Source: {fileName} (Chunk #{chunkIndex}, Score: {hit.Score:F2}) ---");
            contextBuilder.AppendLine(text);
            contextBuilder.AppendLine();

            sources.Add(new
            {
                FileName = fileName,
                ChunkIndex = chunkIndex,
                SimilarityScore = Math.Round(hit.Score, 4),
                Snippet = text
            });
        }

        // 4. Construct the ChatHistory with strict grounding instructions
        var chatHistory = new ChatHistory();
        chatHistory.AddSystemMessage("""
            You are a helpful technical study assistant.
            Answer the user's question using ONLY the provided Context below.
            Rules:
            - Cite the source file name in your answer.
            - If the Context does not contain enough information to answer, clearly state that the notes do not cover it.
            - Do not rely on outside knowledge or invent details.
            """);

        chatHistory.AddUserMessage($"""
            Context:
            {contextBuilder}

            Question: {request.Question}
            """);

        // 5. Generate the grounded response
        var response = await chatService.GetChatMessageContentAsync(
            chatHistory,
            cancellationToken: cancellationToken);

        if (quota is null)
        {
            quota = new UserQuota { ClientKey = clientIp, UsageDate = today, QuestionsAsked = 1 };
            dbContext.UserQuotas.Add(quota);
        }
        else
        {
            quota.QuestionsAsked++;
        }
        await dbContext.SaveChangesAsync(cancellationToken);
        
        return Ok(new
        {
            Answer = response.Content,
            Sources = sources,
            RemainingQuestions = Math.Max(0, DailyQuestionLimit - quota.QuestionsAsked)
        });
    }
    
    [HttpGet("quota")]
    public async Task<IActionResult> GetRemainingQuota(CancellationToken cancellationToken)
    {
        var clientIp = HttpContext.Request.Headers["X-Forwarded-For"].FirstOrDefault()?.Split(',')[0].Trim()
                       ?? HttpContext.Connection.RemoteIpAddress?.ToString()
                       ?? "unknown";
        var today = DateOnly.FromDateTime(DateTime.UtcNow);

        var quota = await dbContext.UserQuotas
            .FirstOrDefaultAsync(q => q.ClientKey == clientIp && q.UsageDate == today, cancellationToken);

        var used = quota?.QuestionsAsked ?? 0;
        return Ok(new
        {
            DailyLimit = DailyQuestionLimit,
            UsedToday = used,
            RemainingQuestions = Math.Max(0, DailyQuestionLimit - used)
        });
    }

    [HttpGet]
    public async Task<IActionResult> GetDocuments(CancellationToken cancellationToken)
    {
        var docs = await dbContext.Documents
            .OrderByDescending(d => d.UploadedAtUtc)
            .Select(d => new
            {
                d.Id,
                d.FileName,
                d.FileSizeBytes,
                d.ChunkCount,
                d.UploadedAtUtc
            })
            .ToListAsync(cancellationToken);

        return Ok(docs);
    }
    
}

public record AskRequest(string Question);