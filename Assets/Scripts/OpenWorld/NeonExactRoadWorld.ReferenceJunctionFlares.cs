using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class NeonExactRoadWorld
{
    [Serializable] sealed class ReferenceFlarePoint {public double x,z;}
    [Serializable] sealed class ReferenceFlare
    {
        public string id,northSourceId,sideSourceId,northEndpoint,sideEndpoint;
        public ReferenceFlarePoint joint;
        public int outsideX;
        public ReferenceFlarePoint[] asphaltXZ;
        public double areaSquareMetres;
    }
    [Serializable] sealed class ReferenceFlareDocument
    {
        public int format;public string revision,mapSha256,referenceSha256,authorshipPath;
        public bool sourceCentrelinesUnchanged,actualVehicleDrive,nativeValidationPending;
        public ReferenceFlare[] corners;
    }
    sealed partial class Source
    {
        void AppendReferenceJunctionFlares(IReadOnlyList<Piece> pieces,ref Rect extent,ref bool first)
        {
            if(!canonical||!NeonReferenceWorldRevision.Enabled)return;
            var asset=Resources.Load<TextAsset>("NeonMap/ReferenceJunctionFlares");
            var authority=Resources.Load<TextAsset>("NeonReferenceWorld/Definition");
            if(asset==null||authority==null)throw new InvalidOperationException("Reviewed reference junction flare data/authority missing");
            var d=JsonUtility.FromJson<ReferenceFlareDocument>(asset.text);
            var a=JsonUtility.FromJson<NeonReferenceWorldRevision.Definition>(authority.text);
            const string map="238e15204eba332fd8b7ee3737a124333a7457823ac073864460959762ebb34c";
            const string reference="032702c266910b08a1280478067fa76772c4397454ed2e0700007ae38b6530f7";
            if(d==null||a==null||d.format!=1||d.revision!="reference-junction-flares-20261116-v1"||
                d.mapSha256!=map||d.referenceSha256!=reference||a.currentMapSha256!=map||a.referenceSha256!=reference||
                NeonExactRoadLayout.Shared.SourceMapSha256!=map||!d.sourceCentrelinesUnchanged||d.actualVehicleDrive||!d.nativeValidationPending||
                d.corners==null||d.corners.Length!=2||d.authorshipPath!="Tools/WorldReference20261116/ReferenceJunctionFlares/Authorship.json")
                throw new InvalidOperationException("Junction flare geometry is not bound to the reviewed current map/reference");
            var byId=new Dictionary<string,Piece>(StringComparer.Ordinal);foreach(var p in pieces)byId.Add(p.Id,p);
            var remaining=new HashSet<string>(StringComparer.Ordinal){"Innenstadt_NW_outer_corner","Innenstadt_NE_outer_corner"};
            bool Finite(double v)=>!double.IsNaN(v)&&!double.IsInfinity(v);
            bool Same(Vector2 point,ReferenceFlarePoint expected)=>expected!=null&&Finite(expected.x)&&Finite(expected.z)&&(double)point.x==expected.x&&(double)point.y==expected.z;
            foreach(var corner in d.corners)
            {
                if(corner==null||!remaining.Remove(corner.id))throw new InvalidOperationException("Unexpected/repeated reviewed junction flare");
                int side=corner.id=="Innenstadt_NW_outer_corner"?-1:1;
                string sideId=side<0?"map:grid:b78326fd5827/u/000":"map:road:wr20261115-innenstadt-east/line";
                if(corner.outsideX!=side||corner.northSourceId!="map:road:wr20261115-innenstadt-north/line"||corner.sideSourceId!=sideId||
                    corner.northEndpoint!=(side<0?"start":"end")||corner.sideEndpoint!="end"||corner.joint==null||
                    corner.joint.x!=side*950.00006103515625||corner.joint.z!=949.99981689453125||
                    corner.asphaltXZ==null||corner.asphaltXZ.Length!=3||corner.areaSquareMetres!=5.28125||
                    !byId.TryGetValue(corner.northSourceId,out var north)||!byId.TryGetValue(corner.sideSourceId,out var edge)||
                    north.Points.Length<2||edge.Points.Length<2||north.Width!=9||edge.Width!=9||
                    !Same(north.Points[side<0?0:north.Points.Length-1],corner.joint)||!Same(edge.Points[edge.Points.Length-1],corner.joint))
                    throw new InvalidOperationException("Reviewed flare source identity/actual joint endpoints changed: "+corner.id);
                double x=corner.joint.x,z=corner.joint.z;
                var expected=side<0?new[]{new P(x-3.25,z),new P(x,z),new P(x,z+3.25)}:
                    new[]{new P(x,z),new P(x+3.25,z),new P(x,z+3.25)};
                var polygon=new List<P>();var vertices=new HashSet<int>{0,1,2};
                foreach(var point in corner.asphaltXZ)
                {
                    if(point==null||!Finite(point.x)||!Finite(point.z))throw new InvalidOperationException("Nonfinite reviewed flare vertex");
                    int match=-1;foreach(int i in vertices)if(point.x==expected[i].X&&point.z==expected[i].Z){match=i;break;}
                    if(match<0)throw new InvalidOperationException("Reviewed bounded flare triangle changed: "+corner.id);
                    vertices.Remove(match);polygon.Add(new P(point.x,point.z));
                }
                polygon=Clean(polygon);if(polygon.Count!=3||Math.Abs(Math.Abs(Area(polygon))-5.28125)>.00000001)
                    throw new InvalidOperationException("Reviewed flare must remain its exact5.28125m2 triangle");
                if(Area(polygon)<0)polygon.Reverse();
                int segment=side<0?0:north.Points.Length-2,owner=-1;
                foreach(var run in runs)if(ReferenceEquals(run.Piece,north)&&run.Segment==segment){owner=run.Owner;break;}
                if(owner<0)throw new InvalidOperationException("Reviewed northern source run missing for flare");
                // This same canonical face participates in road-mesh collision,
                // shared map/class triangles and subtraction from paving. It
                // does not add a street, lane, POI or modified source vertex.
                AddQuad(Asphalt,polygon,owner,ref asphaltCount);
                Rect bounds=Bounds(polygon);
                if(first){extent=bounds;first=false;}
                else extent=Rect.MinMaxRect(Mathf.Min(extent.xMin,bounds.xMin),Mathf.Min(extent.yMin,bounds.yMin),Mathf.Max(extent.xMax,bounds.xMax),Mathf.Max(extent.yMax,bounds.yMax));
            }
            if(remaining.Count!=0)throw new InvalidOperationException("Both reviewed corner endcap repairs must be present");
        }
    }
}
