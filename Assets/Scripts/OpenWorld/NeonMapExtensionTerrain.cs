using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The map also shows the southern sea and the eastern circuit landscape.
// Main-world chunks stay with their streamer. This owner fills only the
// remaining map frame, with physical ground limited to the real Suzuka site.
public sealed class NeonMapExtensionTerrain : MonoBehaviour
{
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Register(){SceneManager.sceneLoaded-=Loaded;SceneManager.sceneLoaded+=Loaded;}
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void First()=>Loaded(SceneManager.GetActiveScene(),LoadSceneMode.Single);
    static void Loaded(Scene scene,LoadSceneMode mode)
    {
        if(scene.path!="Assets/OpenWorld/NeonDistrictOpenWorld.unity"||!NeonMapRebuildMode.Enabled)return;
        foreach(var root in scene.GetRootGameObjects())if(root.GetComponent<NeonMapExtensionTerrain>()!=null)return;
        var owner=new GameObject("Original map circuit landscape and distant terrain");SceneManager.MoveGameObjectToScene(owner,scene);owner.AddComponent<NeonMapExtensionTerrain>();
    }
    IEnumerator Start()
    {
        Rect frame=NeonMasterPlan.Frame,site=NeonSuzukaSite.Bounds;
        site=Rect.MinMaxRect(site.xMin-200,site.yMin-200,site.xMax+200,site.yMax+200);
        var cells=new List<Vector2Int>();
        int x0=Mathf.FloorToInt((frame.xMin+5000)/1000),x1=Mathf.CeilToInt((frame.xMax+5000)/1000)-1;
        int z0=Mathf.FloorToInt((frame.yMin+5000)/1000),z1=Mathf.CeilToInt((frame.yMax+5000)/1000)-1;
        for(int z=z0;z<=z1;z++)for(int x=x0;x<=x1;x++)if(!NeonWorldBounds.StreamsChunk(x,z))cells.Add(new Vector2Int(x,z));
        var streamer=FindFirstObjectByType<NeonWorldStreamer>();
        var checkAgain=new WaitForSecondsRealtime(.25f);
        Camera view=null;
        while(cells.Count>0)
        {
            // External terrain has no chunk owner in the main-world streamer. Use
            // both the look camera and its travel anchor so a distant circuit is
            // prepared on approach, including free camera and covered fast travel.
            if(view==null || !view.isActiveAndEnabled)view=Camera.main;
            Transform anchor=streamer!=null?streamer.player:null;
            if(view==null && anchor==null){yield return checkAgain;continue;}
            float reach=Mathf.Max(1600f,view!=null?view.farClipPlane:0f)+800f;
            float best=reach*reach;
            int index=-1;
            for(int i=0;i<cells.Count;i++)
            {
                float distance=anchor!=null?DistanceToCell(cells[i],anchor.position):float.MaxValue;
                if(view!=null)distance=Mathf.Min(distance,DistanceToCell(cells[i],view.transform.position));
                if(distance<best){best=distance;index=i;}
            }
            if(index<0){yield return checkAgain;continue;}
            var cell=cells[index];
            cells.RemoveAt(index);
            var bounds=new Rect(-5000+cell.x*1000,-5000+cell.y*1000,1000,1000);
            bool physical=bounds.Overlaps(site);
            var owner=new GameObject("Map extension terrain "+cell.x+","+cell.y);owner.transform.SetParent(transform,false);
            var work=NeonExactMapTerrain.BuildChunk(owner.transform,cell.x,cell.y,physical);
            try{while(work.MoveNext())yield return work.Current;}finally{(work as System.IDisposable)?.Dispose();}
            if(physical)
            {
                var vegetation=NeonMapVegetation.BuildChunk(owner.transform,cell.x,cell.y);
                try{while(vegetation.MoveNext())yield return vegetation.Current;}finally{(vegetation as System.IDisposable)?.Dispose();}
            }
        }
    }

    static float DistanceToCell(Vector2Int cell,Vector3 position)
    {
        float dx=Mathf.Max(0f,Mathf.Abs(position.x-(-4500+cell.x*1000))-500f);
        float dz=Mathf.Max(0f,Mathf.Abs(position.z-(-4500+cell.y*1000))-500f);
        return dx*dx+dz*dz;
    }
}
