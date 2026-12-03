using FellowOakDicom;
using Midss.Infrastructure.Services;

namespace Midss.Tests.Inference;

public sealed class ModalityDetectorTests
{
    [Fact]
    public void DetectModality_ReadsTagAndTrimsPadding()
    {
        var dataset = new DicomDataset { { DicomTag.Modality, "OP " } };

        Assert.Equal("OP", ModalityDetector.DetectModality(dataset));
    }

    [Fact]
    public void DetectModality_MissingTag_ReturnsNull()
    {
        Assert.Null(ModalityDetector.DetectModality(new DicomDataset()));
    }

    [Theory]
    [InlineData("OP", true)]
    [InlineData("ct", true)]
    [InlineData("ZZ", false)]
    [InlineData(null, false)]
    public void IsValidModality_KnownCodesOnly(string? modality, bool expected)
    {
        Assert.Equal(expected, ModalityDetector.IsValidModality(modality));
    }

    [Fact]
    public void GetModalityDescription_UnknownCode_ReturnsUnknown()
    {
        Assert.Equal("Unknown", ModalityDetector.GetModalityDescription("ZZ"));
    }
}
