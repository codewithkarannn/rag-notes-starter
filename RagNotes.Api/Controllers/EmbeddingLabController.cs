using System.Numerics.Tensors;
using Microsoft.AspNetCore.Mvc;
using Microsoft.SemanticKernel.Embeddings;

namespace RagNotes.Api.Controllers;

[ApiController]
[Route("api/lab")]
public class EmbeddingLabController(ITextEmbeddingGenerationService embeddingService) : ControllerBase
{
    [HttpGet("compare")]
    public async Task<IActionResult> CompareSentences(CancellationToken cancellationToken)
    {
        var sentences = new List<string>
        {
            "Always dispose unmanaged database connections using the using statement in C#.",
            "How do I prevent memory leaks when working with IDisposable in .NET?",
            "Boil pasta in salted water for 10 minutes until al dente."
        };

        // Generate embeddings for all 3 sentences in a single batched API call
        var embeddings = await embeddingService.GenerateEmbeddingsAsync(sentences, cancellationToken: cancellationToken);

        var vec1 = embeddings[0].Span;
        var vec2 = embeddings[1].Span;
        var vec3 = embeddings[2].Span;

        // .NET's built-in hardware-accelerated CosineSimilarity!
        float techVsTechScore = TensorPrimitives.CosineSimilarity(vec1, vec2);
        float techVsPastaScore = TensorPrimitives.CosineSimilarity(vec1, vec3);

        return Ok(new
        {
            VectorDimensions = vec1.Length,
            FirstFiveNumbersOfVec1 = vec1[..5].ToArray(),
            Comparison1 = new
            {
                SentenceA = sentences[0],
                SentenceB = sentences[1],
                CosineSimilarity = Math.Round(techVsTechScore, 4)
            },
            Comparison2 = new
            {
                SentenceA = sentences[0],
                SentenceB = sentences[2],
                CosineSimilarity = Math.Round(techVsPastaScore, 4)
            }
        });
    }
}