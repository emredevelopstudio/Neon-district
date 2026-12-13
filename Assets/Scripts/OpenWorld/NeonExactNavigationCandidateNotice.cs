using UnityEngine;

// The explicitly authorized Windows measurement candidate stays visibly
// unvalidated. The overlay never changes GPS or accepts a failed report.
public sealed class NeonExactNavigationCandidateNotice : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Install()
    {
        var args=System.Environment.GetCommandLineArgs();
        if(!Debug.isDebugBuild && !Application.isEditor && !System.Array.Exists(args,a=>a=="-neon-show-qa" || a.StartsWith("-career-") || a.EndsWith("-qa")))return;
        if(!NeonExactRoadWorld.Enabled || FindAnyObjectByType<NeonExactNavigationCandidateNotice>()!=null)return;
        var asset=Resources.Load<TextAsset>(NeonExactRoadActivation.Resource);
        var marker=asset==null?null:JsonUtility.FromJson<NeonExactRoadActivation.Manifest>(asset.text);
        if(marker==null||marker.buildPurpose!="candidate-test"||!marker.qaPending)return;
        var root=new GameObject("QA_PENDING map-world test candidate");DontDestroyOnLoad(root);root.AddComponent<NeonExactNavigationCandidateNotice>();
    }
    void OnGUI()
    {
        var previous=GUI.color;GUI.color=new Color(.03f,.05f,.07f,.9f);GUI.DrawTexture(new Rect(12,12,220,22),Texture2D.whiteTexture);
        GUI.color=new Color(1f,.82f,.28f);GUI.Label(new Rect(20,16,205,20),"QA_PENDING  ·  Testbuild");GUI.color=previous;
    }
}
