using UnityEngine;

// Only the status line and indicator animate. The device itself is authored.
public sealed class NeonLeaderboardDeviceView : MonoBehaviour
{
    public TextMesh interaction,scope;
    public Renderer indicator;
    NeonLeaderboardTablet owner;MaterialPropertyBlock block;float next;
    void Awake(){owner=GetComponentInParent<NeonLeaderboardTablet>();block=new MaterialPropertyBlock();}
    void Update()
    {
        if(owner==null||Time.unscaledTime<next)return;next=Time.unscaledTime+.3f;
        bool near=owner.CanUse();
        if(interaction!=null)interaction.text=near?NeonInputBindings.Key(NeonInputBindings.Action.Interact)+"  /  BESTENLISTE ÖFFNEN":"RUNDEN. REKORDE. PLATZIERUNGEN.";
        if(scope!=null)scope.text=NeonVillaPresence.Active!=null?"GEMEINSAME ONLINE-ZEITEN":"DEINE PERSÖNLICHEN ZEITEN";
        if(indicator!=null){block.SetColor("_EmissionColor",new Color(.05f,.7f,.6f)*(near?1.1f:.35f));indicator.SetPropertyBlock(block);}
    }
}
