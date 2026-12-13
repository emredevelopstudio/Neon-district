#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;

public static class NeonExactVegetationValidation
{
    public static void Run()
    {
        try{Validate();if(Application.isBatchMode)EditorApplication.Exit(0);}
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    public static void Validate()
    {
        bool roads=NeonExactRoadWorld.AuditForce,buildings=NeonExactBuildingLayout.AuditForce,pois=NeonExactPoiLayout.AuditForce;
        try
        {
            NeonExactRoadWorld.AuditForce=true;NeonExactBuildingLayout.AuditForce=true;NeonExactPoiLayout.AuditForce=true;
            NeonWorldExpansionPlan.PrepareExactBuildings();Require(NeonExactBuildingLayout.Ready,"Finalized building registry ready");
            var layout=NeonExactRoadLayout.Shared;int roadMasks=0,buildingMasks=0,affectedChunks=0,originalTrees=0,retainedTrees=0;
            foreach(var segment in layout.Segments)
            {
                var center=(segment.A+segment.B)*.5f;CheckMask(center,0);roadMasks++;
                if(segment.SidewalkWidth>0)foreach(int side in new[]{-1,1})
                {var normal=(segment.NativeNormalA+segment.NativeNormalB)*.5f;CheckMask(center+normal*(segment.Width*.5f+segment.SidewalkWidth*.8f)*side,0);roadMasks++;}
            }
            foreach(var round in NeonExactRoundabouts.Definitions)CheckMask(round.Center,0);
            foreach(var record in NeonExactBuildingLayout.Records)
            {Require(NeonVegetationReservations.ExactOccupied(record.center.x,record.center.y,0),"Placed building footprint masked "+record.id);buildingMasks++;}
            foreach(var rect in NeonExactPoiLayout.ProposedReservations)CheckMask(rect.center,0);
            foreach(var rect in new[]{NeonExactPoiLayout.HomeAccessReservation,NeonExactPoiLayout.WorkshopAccessReservation,NeonExactPoiLayout.FontanellesAccessReservation,NeonExactPoiLayout.MeditationAccessReservation})CheckMask(rect.center,0);
            ValidateMatrixFiltering(layout);
            string suffix=NeonVegetationReservations.ExactReservationSuffix;
            Require(suffix.StartsWith(":exact:")&&NeonForestLayout.ExpansionReservationKey.EndsWith(suffix),"Cached forest key includes exact effective geometry");
            for(int z=0;z<10;z++)for(int x=0;x<10;x++)
            {
                var prefab=Resources.Load<GameObject>(NeonForestChunk.ResourcePath(x,z));if(prefab==null)continue;
                var stock=prefab.GetComponent<NeonForestChunk>();if(stock==null)continue;bool affected=false;
                foreach(var cell in stock.cells)foreach(var tree in cell.trees)
                    if(NeonVegetationReservations.ExactOccupied(tree.position.x,tree.position.z,7)){affected=true;break;}
                if(!affected)continue;
                var original=new HashSet<string>();var mandatory=new HashSet<string>();
                foreach(var cell in stock.cells)foreach(var tree in cell.trees)
                {string key=TreeKey(tree);original.Add(key);if(!NeonVegetationReservations.Occupies(tree.position.x,tree.position.z,7))mandatory.Add(key);originalTrees++;}
                var instance=UnityEngine.Object.Instantiate(prefab);Mesh[] cachedStems=null;
                try
                {
                    int objectsBefore=instance.GetComponentsInChildren<Transform>(true).Length;
                    var forest=instance.GetComponent<NeonForestChunk>();forest.RefreshExpansionReservations();
                    Require(instance.GetComponentsInChildren<Transform>(true).Length==objectsBefore,"No per-tree scene objects created");
                    var retained=new HashSet<string>();cachedStems=new Mesh[forest.cells.Length];
                    for(int c=0;c<forest.cells.Length;c++)
                    {
                        var cell=forest.cells[c];int expectedVertices=0;
                        foreach(var tree in cell.trees)
                        {
                            string key=TreeKey(tree);Require(original.Contains(key),"Retained tree has identical original position/species/shape/yaw");retained.Add(key);retainedTrees++;
                            Require(!NeonVegetationReservations.ExactOccupied(tree.position.x,tree.position.z,7),"No tree retained on exact road/sidewalk/POI/placed building");
                            expectedVertices+=forest.bank.species[tree.species].stem.Length*8;
                        }
                        var holder=forest.transform.Find("Solid forest stems "+(c%4)+" "+(c/4));var collider=holder!=null?holder.GetComponent<MeshCollider>():null;
                        Require(collider!=null,"Existing batched trunk collider retained");cachedStems[c]=collider.sharedMesh;
                        Require((collider.sharedMesh!=null?collider.sharedMesh.vertexCount:0)==expectedVertices,"Real trunk collision mesh matches exactly the filtered tree instances");
                    }
                    Require(mandatory.IsSubsetOf(retained),"Every unconflicted stock tree retained unchanged");
                }
                finally{UnityEngine.Object.DestroyImmediate(instance);}
                var replay=UnityEngine.Object.Instantiate(prefab);
                try
                {
                    var forest=replay.GetComponent<NeonForestChunk>();forest.RefreshExpansionReservations();
                    for(int c=0;c<forest.cells.Length;c++)
                    {
                        var holder=forest.transform.Find("Solid forest stems "+(c%4)+" "+(c/4));
                        Require(ReferenceEquals(holder.GetComponent<MeshCollider>().sharedMesh,cachedStems[c]),"Stream reload reuses matching shared trunk collision mesh");
                    }
                }
                finally{UnityEngine.Object.DestroyImmediate(replay);}
                affectedChunks++;Debug.Log("EXACT VEGETATION CHUNK PASS "+x+","+z);
            }
            Require(affectedChunks>0,"Actual cached forest stock intersects new roads/lots and was exercised");
            Debug.Log("EXACT VEGETATION PASS roadMasks="+roadMasks+" buildingMasks="+buildingMasks+" affectedCachedChunks="+affectedChunks+" originalTrees="+originalTrees+" retainedTrees="+retainedTrees+"; unchanged retained matrices, matching physical batched stems and session-cache replay; no tree GameObject expansion.");
        }
        finally{NeonExactRoadWorld.AuditForce=roads;NeonExactBuildingLayout.AuditForce=buildings;NeonExactPoiLayout.AuditForce=pois;}
    }
    public static void ReferenceRun()
    {
        try
        {
            Require(!NeonExactRoadWorld.Enabled,"Use -neon-exact-roads-off for reference validation");
            var source=new[]{Matrix4x4.TRS(new Vector3(-12,0,0),Quaternion.Euler(0,37,0),new Vector3(1,2,1))};
            Require(ReferenceEquals(source,NeonVegetationReservations.FilterExactInstances(source)),"Reference mode returns original tree instances unchanged");
            Require(NeonVegetationReservations.ExactReservationSuffix==string.Empty&&!NeonVegetationReservations.ExactOccupied(-12,0,3),"No exact masks/cache suffix in reference mode");
            Debug.Log("EXACT VEGETATION REFERENCE PASS");if(Application.isBatchMode)EditorApplication.Exit(0);
        }
        catch(Exception e){Debug.LogException(e);if(Application.isBatchMode)EditorApplication.Exit(1);else throw;}
    }
    static void ValidateMatrixFiltering(NeonExactRoadLayout layout)
    {
        var source=new List<Matrix4x4>();var expected=new HashSet<string>();
        for(int i=0;i<12;i++)
        {var s=layout.Segments[i];var p=(s.A+s.B)*.5f;source.Add(Matrix4x4.TRS(new Vector3(p.x,17.25f,p.y),Quaternion.Euler(0,17*i,0),new Vector3(.8f,1.1f,.9f)));}
        for(int z=-4850;z<4850&&expected.Count<24;z+=173)for(int x=-4850;x<4850&&expected.Count<24;x+=181)
        {
            var matrix=Matrix4x4.TRS(new Vector3(x,31.375f,z),Quaternion.Euler(0,41,0),new Vector3(.8f,1.1f,.9f));
            if(NeonVegetationReservations.ExactOccupied(x,z,NeonVegetationReservations.TreePadding(matrix)))continue;
            source.Add(matrix);expected.Add(MatrixKey(matrix));
        }
        Require(expected.Count==24,"Unconflicted matrix controls found");
        var filtered=NeonVegetationReservations.FilterExactInstances(source);Require(filtered.Count==expected.Count,"Only road-conflicted instances removed");
        foreach(var matrix in filtered)Require(expected.Remove(MatrixKey(matrix)),"Every surviving complete matrix is bit-identical");Require(expected.Count==0,"All off-road matrix controls retained");
    }
    static void CheckMask(Vector2 p,float margin)
    {Require(NeonVegetationReservations.ExactOccupied(p.x,p.y,margin),"Exact protected surface masked at "+p);Require(NeonVegetationReservations.MayContain(p.x,p.y),"Tile broad phase has no exact-mask false negative at "+p);}
    static string TreeKey(NeonForestLayout.Tree t)=>NeonExactRoadLayout.Bits(t.position.x)+":"+NeonExactRoadLayout.Bits(t.position.y)+":"+NeonExactRoadLayout.Bits(t.position.z)+":"+NeonExactRoadLayout.Bits(t.height)+":"+NeonExactRoadLayout.Bits(t.width)+":"+NeonExactRoadLayout.Bits(t.yaw)+":"+t.species;
    static string MatrixKey(Matrix4x4 matrix){var text=new StringBuilder();for(int i=0;i<16;i++)text.Append(NeonExactRoadLayout.Bits(matrix[i])).Append('|');return text.ToString();}
    static void Require(bool condition,string message){if(!condition)throw new InvalidOperationException("EXACT VEGETATION FAIL: "+message);}
}
#endif
