using System;
using System.IO;
using UnityEngine;

/// <summary>Delivers a newer road network to an existing player without a full
/// Unity build. The file names the exact built-in network it replaces, so a
/// later full build with its own newer network ignores it automatically. The
/// replacement passes the same identity, topology and point-bit digest checks;
/// any problem keeps the built-in network.</summary>
public static class NeonNavigationPatch
{
    public const string Magic="NEONNAV1";
    public static string FileFor(string builtInDigest)=>
        Path.Combine(Application.streamingAssetsPath,"NeonMap","Navigation-"+builtInDigest.Substring(0,8)+".bytes");

    public static NeonEuropeanRoadNetwork.Network Restore(NeonExactNavigationBake builtIn)
    {
        NeonExactNavigationBake patch=null;
        try
        {
            patch=Read(builtIn);
            if(patch!=null)
            {
                var network=NeonEuropeanRoadNetwork.RestoreExactBake(patch);
                Debug.Log("NAVIGATION PATCH active: "+patch.networkGeometrySha256+" lanes="+network.Lanes.Count+" movements="+network.Movements.Count);
                return network;
            }
        }
        catch(Exception error)
        {
            Debug.LogWarning("NAVIGATION PATCH ignored, built-in network kept: "+error.Message);
        }
        finally
        {
            if(patch!=null)UnityEngine.Object.DestroyImmediate(patch);
        }
        return NeonEuropeanRoadNetwork.RestoreExactBake(builtIn);
    }
    static NeonExactNavigationBake Read(NeonExactNavigationBake builtIn)
    {
        if(builtIn==null||string.IsNullOrEmpty(builtIn.networkGeometrySha256)||builtIn.networkGeometrySha256.Length!=64)return null;
        string path=FileFor(builtIn.networkGeometrySha256);
        if(!File.Exists(path))return null;
        using(var stream=new MemoryStream(File.ReadAllBytes(path)))
        using(var reader=new BinaryReader(stream))
        {
            if(reader.ReadString()!=Magic)throw new InvalidDataException("Unknown file format");
            if(reader.ReadString()!=builtIn.networkGeometrySha256)throw new InvalidDataException("File belongs to another built-in network");
            if(reader.ReadString()!=builtIn.mapSha256)throw new InvalidDataException("File belongs to another map");
            var result=ScriptableObject.CreateInstance<NeonExactNavigationBake>();
            try
            {
                result.networkGeometrySha256=reader.ReadString();
                result.roads=new NeonExactNavigationBake.RoadData[Count(reader)];
                for(int i=0;i<result.roads.Length;i++)
                {
                    var road=new NeonExactNavigationBake.RoadData();
                    road.id=reader.ReadString();road.sourceId=reader.ReadString();road.start=reader.ReadString();road.end=reader.ReadString();
                    road.kind=(NeonEuropeanRoadNetwork.RoadKind)reader.ReadInt32();
                    road.width=reader.ReadSingle();road.laneWidth=reader.ReadSingle();road.laneCount=reader.ReadInt32();road.oneWay=reader.ReadBoolean();
                    road.points=Points(reader);result.roads[i]=road;
                }
                result.lanes=new NeonExactNavigationBake.LaneData[Count(reader)];
                for(int i=0;i<result.lanes.Length;i++)
                {
                    var lane=new NeonExactNavigationBake.LaneData();
                    lane.id=reader.ReadString();lane.start=reader.ReadString();lane.end=reader.ReadString();
                    lane.road=reader.ReadInt32();lane.index=reader.ReadInt32();lane.forward=reader.ReadBoolean();
                    lane.points=Points(reader);result.lanes[i]=lane;
                }
                result.movements=new NeonExactNavigationBake.MovementData[Count(reader)];
                for(int i=0;i<result.movements.Length;i++)
                {
                    var movement=new NeonExactNavigationBake.MovementData();
                    movement.from=reader.ReadInt32();movement.to=reader.ReadInt32();
                    movement.direction=(NeonEuropeanRoadNetwork.Turn)reader.ReadInt32();movement.rule=(NeonEuropeanRoadNetwork.Priority)reader.ReadInt32();
                    movement.points=Points(reader);result.movements[i]=movement;
                }
                if(stream.Position!=stream.Length)throw new InvalidDataException("Unexpected data at the end of the file");
                return result;
            }
            catch
            {
                UnityEngine.Object.DestroyImmediate(result);
                throw;
            }
        }
    }
    static int Count(BinaryReader reader)
    {
        int count=reader.ReadInt32();
        if(count<1||count>1000000)throw new InvalidDataException("Implausible element count");
        return count;
    }
    static Vector3[] Points(BinaryReader reader)
    {
        var points=new Vector3[Count(reader)];
        for(int i=0;i<points.Length;i++)
        {
            float x=reader.ReadSingle(),y=reader.ReadSingle(),z=reader.ReadSingle();
            points[i]=new Vector3(x,y,z);
        }
        return points;
    }
}
