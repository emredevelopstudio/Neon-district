#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Regression: tile streaming order must not spend the detailed grass budget
// on distant roots while nearer, already checked original roots are available.
public static class NeonGroundGrassSelectionValidation
{
    delegate void Offer(in Matrix4x4 value,float distanceSquared);
    const BindingFlags Hidden=BindingFlags.Instance|BindingFlags.NonPublic|BindingFlags.Public;
    [Serializable] sealed class Report
    {
        public bool passed,originalMatricesPreserved,orderIndependent,zeroManagedAllocation;
        public int candidates,capacity,orders;public long allocatedBytes;public string error,utc;
    }
    public static void Validate()
    {
        var report=new Report{utc=DateTime.UtcNow.ToString("o"),capacity=NeonInstancedGrass.MaximumNativeLawnNear};
        GameObject owner=null;
        try
        {
            owner=new GameObject("Owned nearest native grass selection regression");
            var grass=owner.AddComponent<NeonInstancedGrass>();var type=typeof(NeonInstancedGrass);
            var offer=(Offer)Delegate.CreateDelegate(typeof(Offer),grass,type.GetMethod("OfferNativeNear",Hidden));
            var batch=type.GetField("nativeLawnNearDraw",Hidden).GetValue(grass);var batchType=batch.GetType();
            var count=batchType.GetField("count",Hidden);var values=(Matrix4x4[])batchType.GetField("instances",Hidden).GetValue(batch);
            var candidates=(from z in Enumerable.Range(-18,37) from x in Enumerable.Range(-18,37)
                select Matrix4x4.TRS(new Vector3(x*.27f,-.012f,z*.27f),Quaternion.Euler(0,x*17+z*29,0),new Vector3(1.3f,.54f,1.3f))).ToArray();
            report.candidates=candidates.Length;
            float Distance(Matrix4x4 m)=>m.m03*m.m03+m.m23*m.m23;
            string Key(Matrix4x4 m)=>m.m03.ToString("R",System.Globalization.CultureInfo.InvariantCulture)+","+m.m23.ToString("R",System.Globalization.CultureInfo.InvariantCulture);
            var expected=candidates.OrderBy(Distance).ThenBy(m=>m.m03).ThenBy(m=>m.m23).Take(report.capacity).ToDictionary(Key);
            var shuffled=candidates.ToArray();var random=new System.Random(761116);
            for(int i=shuffled.Length-1;i>0;i--){int j=random.Next(i+1);var value=shuffled[i];shuffled[i]=shuffled[j];shuffled[j]=value;}
            foreach(var order in new[]{candidates,candidates.Reverse().ToArray(),shuffled})
            {
                count.SetValue(batch,0);
                // Warm the actual delegate/JIT before measuring the bounded pass.
                offer(order[0],Distance(order[0]));count.SetValue(batch,0);
                long before=GC.GetAllocatedBytesForCurrentThread();
                foreach(var matrix in order)offer(matrix,Distance(matrix));
                report.allocatedBytes+=GC.GetAllocatedBytesForCurrentThread()-before;
                if((int)count.GetValue(batch)!=report.capacity)throw new InvalidOperationException("Near grass cap changed");
                var seen=new System.Collections.Generic.HashSet<string>();
                for(int i=0;i<report.capacity;i++)
                    if(!seen.Add(Key(values[i]))||!expected.TryGetValue(Key(values[i]),out var original)||values[i]!=original)
                        throw new InvalidOperationException("Streaming order displaced a nearest root or altered its original matrix");
                report.orders++;
            }
            report.orderIndependent=report.orders==3;report.originalMatricesPreserved=true;
            report.zeroManagedAllocation=report.allocatedBytes==0;
            if(!report.zeroManagedAllocation)throw new InvalidOperationException("Near grass selection allocated during its candidate loop");
            report.passed=true;
        }
        catch(Exception e){report.error=e.ToString();throw;}
        finally
        {
            if(owner!=null)UnityEngine.Object.DestroyImmediate(owner);
            const string folder="WorldRecovery20261116/GroundGrass";Directory.CreateDirectory(folder);
            File.WriteAllText(folder+"/Native-Nearest-Selection.json",JsonUtility.ToJson(report,true));
        }
    }
}
#endif
