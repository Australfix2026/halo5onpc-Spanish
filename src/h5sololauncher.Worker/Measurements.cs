namespace H5SoloLauncher.Worker;

/// <summary>Opt-in measurements compiled only into test builds (-p:H5Experiment=MedirPso). Normal builds pass 0.</summary>
public static class Measurements
{
#if EXPERIMENT_MEDIR_PSO
    /// <summary>Performance stage 1: time Forge's pipeline creations (summary in play.log, events in diag\pso.csv).</summary>
    public const uint DeformationOptions=2;
#else
    public const uint DeformationOptions=0;
#endif
    public static string? Name=>DeformationOptions==0?null:"MedirPso";
}
