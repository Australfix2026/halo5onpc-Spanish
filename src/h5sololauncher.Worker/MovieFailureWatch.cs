using H5SoloLauncher.Core;

namespace H5SoloLauncher.Worker;

/// <summary>
/// H5-028: while monitoring a running Forge, a failed movie helper (phase 3, for example the opening's audio clock on
/// a 44.1 kHz device before 07/12/2026) only means that movie's clock adjustment was skipped. It used to throw out of
/// the status check and end monitoring, so "Close Forge after leaving a mission" stopped working. Now the failure is
/// written to play.log once, with its full message, and monitoring goes on. Any other error still ends the check.
/// </summary>
public sealed class MovieFailureWatch(Action<object> log)
{
    public const string FailureCode="CAMPAIGN_MOVIE_FAILED";
    private bool logged;
    public bool Logged=>logged;
    public CampaignMovieStatus Read(Func<CampaignMovieStatus> call)
    {
        try{return call();}
        catch(CacheException error) when(error.Code==FailureCode)
        {
            if(!logged){logged=true;log(new{eventName="Movie helper failed",message=error.Message,monitoring="continues"});}
            return new(3,0,0,0,error.Message);
        }
    }
    /// <summary>Phase 2 = movie support ready. While monitoring, phase 3 (a reported movie failure) is tolerated too.</summary>
    public static bool Healthy(CampaignMovieStatus movie,bool monitoring)=>movie.Phase==2 || (monitoring && movie.Phase==3);
}
