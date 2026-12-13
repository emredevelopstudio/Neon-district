using System.Collections.Generic;
using UnityEngine.Networking;
internal sealed partial class NeonVillaPresence
{
    internal const int MinTrialMilliseconds=1000,MaxTrialMilliseconds=300000;
    private UnityWebRequest trialListRequest,trialSubmitRequest;
    private object pendingTrialBest;
    internal IReadOnlyList<NeonRaceLeaderboard.Result> TrialRows=>NeonRankedClient.Rows;
    internal bool TrialListLoading=>NeonRankedClient.Loading;
    internal string TrialListMessage=>NeonRankedClient.BoardStatus;
    internal string TrialUploadMessage=>NeonRankedClient.Status;
    internal bool CanDriveOnlineTrial=>Active==this && Driving && localCar!=null;
    internal void RefreshTrialBoard()=>NeonRankedClient.SelectBoard("suzuka.lap");
    internal void SubmitTrialBest(string vehicle,int milliseconds) { /* Client totals are never published. */ }
    private void UpdateTrialBoard() { }
}
