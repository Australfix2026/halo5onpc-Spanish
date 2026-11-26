using H5SoloLauncher.Worker;
using Xunit;

namespace H5SoloLauncher.Tests;

public sealed class MeasurementsTests
{
    [Fact]
    public void NormalBuildsNeverTimePipelines()
    {
#if !EXPERIMENT_MEDIR_PSO
        // The suite builds without -p:H5Experiment: Forge's pipeline creation must stay untouched for players.
        Assert.Equal(0u, Measurements.DeformationOptions);
        Assert.Null(Measurements.Name);
#endif
    }

    [Fact]
    public void PipelineTimingUsesTheHelperOptionBitAndNothingElse()
    {
        // Option 1 is the H5-019 shader diagnostic; a measurement build must pass only bit 2.
        Assert.True(Measurements.DeformationOptions is 0u or 2u);
        Assert.Equal(Measurements.DeformationOptions == 0, Measurements.Name is null);
    }
}
