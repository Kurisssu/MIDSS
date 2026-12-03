using Microsoft.Extensions.Logging.Abstractions;
using Midss.Core.Entities;
using Midss.Infrastructure.Services;
using Midss.Tests.TestSupport;

namespace Midss.Tests.Inference;

public sealed class AIModelSelectorServiceTests
{
    [Fact]
    public async Task GetModelsByModalityAsync_ReturnsActiveCompatibleModelsByAccuracy()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        db.AIModels.AddRange(
            Model("fundus-low", "OP", accuracy: 0.70m),
            Model("fundus-high", "OP,XC", accuracy: 0.90m),
            Model("legacy-any", null, accuracy: 0.80m),
            Model("ct-only", "CT", accuracy: 0.99m),
            Model("inactive", "OP", accuracy: 0.95m, isActive: false));
        await db.SaveChangesAsync();
        var selector = new AIModelSelectorService(db, NullLogger<AIModelSelectorService>.Instance);

        var models = await selector.GetModelsByModalityAsync("op");

        Assert.Equal(["fundus-high", "legacy-any", "fundus-low"], models.Select(m => m.Name));
    }

    [Fact]
    public async Task GetModelsByModalityAsync_EmptyModality_ReturnsEmpty()
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var selector = new AIModelSelectorService(db, NullLogger<AIModelSelectorService>.Instance);

        Assert.Empty(await selector.GetModelsByModalityAsync(" "));
    }

    [Theory]
    [InlineData(null, "OP", true)]
    [InlineData("OP", "op", true)]
    [InlineData("CT", "OP", false)]
    [InlineData("OP", "", false)]
    public void IsModelCompatibleWithModality_FollowsTargetModality(string? target, string modality, bool expected)
    {
        using var db = TestDb.Create(new FakeTenantContext());
        var selector = new AIModelSelectorService(db, NullLogger<AIModelSelectorService>.Instance);

        Assert.Equal(expected, selector.IsModelCompatibleWithModality(Model("m", target, 0.5m), modality));
    }

    private static AIModel Model(string name, string? targetModality, decimal accuracy, bool isActive = true) => new()
    {
        Id = Guid.NewGuid(),
        Name = name,
        Task = "retinopathy",
        Version = name,
        StorageFileName = $"{name}.onnx",
        TargetModality = targetModality,
        Accuracy = accuracy,
        IsActive = isActive
    };
}
