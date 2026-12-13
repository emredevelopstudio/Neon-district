using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Stopwatch=System.Diagnostics.Stopwatch;

// Production candidate: retain every existing renderer policy, replace recurring
// global renderer arrays with a reusable, bounded hierarchy reconciliation walk.
public sealed class NeonNatureRendererDiscovery:IDisposable
{
    [Serializable] public sealed class Counters
    {
        public long slices,visitedTransforms,newRendererVisits,completedSweeps,priorityRoots,allocatedBytesOnNewDiscovery,allocatedBytesIdle,capacityGrowths;
        public int pendingRootsMaximum,maximumDepth;public double maximumSliceMs,lastSliceMs;
    }
    struct Cursor{public Transform node;public int child;public Cursor(Transform value){node=value;child=-1;}}
    readonly Action<MeshRenderer> consume;
    readonly List<Cursor> priorityStack=new List<Cursor>(128),sceneStack=new List<Cursor>(128);
    readonly List<Transform> pending=new List<Transform>(256);
    readonly HashSet<Transform> queued=new HashSet<Transform>();
    readonly List<Scene> scenes=new List<Scene>(16);
    readonly List<GameObject> sceneRoots=new List<GameObject>(4096);
    readonly bool globalScenes;
    int pendingAt,rootAt,sceneAt;Transform priorityRoot;
    public readonly Counters Totals=new Counters();
    public NeonNatureRendererDiscovery(Action<MeshRenderer> visit,bool includeLoadedScenes=true)
    {
        consume=visit??throw new ArgumentNullException(nameof(visit));globalScenes=includeLoadedScenes;
        SceneManager.sceneLoaded+=Loaded;
        if(globalScenes)ObserveLoadedScenes();
    }
    void Loaded(Scene scene,LoadSceneMode mode){if(globalScenes)ObserveScene(scene);}
    void ObserveLoadedScenes(){for(int i=0;i<SceneManager.sceneCount;i++)ObserveScene(SceneManager.GetSceneAt(i));}
    public void ObserveScene(Scene scene)
    {
        if(!scene.IsValid())return;
        foreach(var known in scenes)if(known==scene)return;
        scenes.Add(scene);
    }
    public void Enqueue(Transform root)
    {
        if(root==null)return;ObserveScene(root.gameObject.scene);
        if(queued.Add(root)){if(pending.Count==pending.Capacity)Totals.capacityGrowths++;pending.Add(root);Totals.priorityRoots++;Totals.pendingRootsMaximum=Math.Max(Totals.pendingRootsMaximum,pending.Count-pendingAt);}
    }
    public void RecordNewRenderer()=>Totals.newRendererVisits++;
    bool Step(List<Cursor> stack)
    {
        if(stack.Count>0)
        {
            int top=stack.Count-1;var cursor=stack[top];
            if(cursor.node==null||!cursor.node.gameObject.activeInHierarchy){stack.RemoveAt(top);return true;}
            if(cursor.child<0)
            {
                cursor.child=0;stack[top]=cursor;
                if(cursor.node.TryGetComponent<MeshRenderer>(out var renderer))consume(renderer);
                Totals.visitedTransforms++;return true;
            }
            if(cursor.child>=cursor.node.childCount){stack.RemoveAt(top);return true;}
            var child=cursor.node.GetChild(cursor.child++);stack[top]=cursor;
            if(stack.Count==stack.Capacity)Totals.capacityGrowths++;
            stack.Add(new Cursor(child));Totals.maximumDepth=Math.Max(Totals.maximumDepth,stack.Count);
            return true;
        }
        return false;
    }
    bool PriorityStep()
    {
        if(Step(priorityStack))return true;
        if(!ReferenceEquals(priorityRoot,null)){queued.Remove(priorityRoot);priorityRoot=null;return true;}
        if(pendingAt>=pending.Count){pending.Clear();pendingAt=0;return false;}
        var next=pending[pendingAt++];
        if(next==null){queued.Remove(next);return true;}
        priorityRoot=next;priorityStack.Add(new Cursor(priorityRoot));return true;
    }
    bool SceneStep()
    {
        if(Step(sceneStack))return true;
        if(rootAt<sceneRoots.Count)
        {
            var root=sceneRoots[rootAt++];
            if(root!=null)sceneStack.Add(new Cursor(root.transform));return true;
        }
        sceneRoots.Clear();rootAt=0;
        if(sceneAt<scenes.Count)
        {
            var scene=scenes[sceneAt++];if(!scene.IsValid()||!scene.isLoaded)return true;
            if(sceneRoots.Capacity<scene.rootCount){sceneRoots.Capacity=scene.rootCount*2;Totals.capacityGrowths++;}
            // Unity exposes root enumeration as one atomic list fill. All
            // hierarchy visits/pops/pushes and subsequent roots are bounded.
            scene.GetRootGameObjects(sceneRoots);return true;
        }
        sceneAt=0;Totals.completedSweeps++;if(globalScenes)ObserveLoadedScenes();return false;
    }
    public void Tick(double milliseconds=.5,int maximumTransforms=192)
    {
        long started=Stopwatch.GetTimestamp(),allocated=GC.GetAllocatedBytesForCurrentThread(),newBefore=Totals.newRendererVisits;
        int work=0;
        while(work<maximumTransforms)
        {
            bool progressed=PriorityStep()||SceneStep();if(!progressed)break;work++;
            if((Stopwatch.GetTimestamp()-started)*1000.0/Stopwatch.Frequency>=milliseconds)break;
        }
        long bytes=Math.Max(0,GC.GetAllocatedBytesForCurrentThread()-allocated);
        if(Totals.newRendererVisits==newBefore)Totals.allocatedBytesIdle+=bytes;else Totals.allocatedBytesOnNewDiscovery+=bytes;
        Totals.lastSliceMs=(Stopwatch.GetTimestamp()-started)*1000.0/Stopwatch.Frequency;Totals.maximumSliceMs=Math.Max(Totals.maximumSliceMs,Totals.lastSliceMs);Totals.slices++;
    }
    public Counters Snapshot()=>new Counters{slices=Totals.slices,visitedTransforms=Totals.visitedTransforms,newRendererVisits=Totals.newRendererVisits,completedSweeps=Totals.completedSweeps,priorityRoots=Totals.priorityRoots,allocatedBytesOnNewDiscovery=Totals.allocatedBytesOnNewDiscovery,allocatedBytesIdle=Totals.allocatedBytesIdle,capacityGrowths=Totals.capacityGrowths,pendingRootsMaximum=Totals.pendingRootsMaximum,maximumDepth=Totals.maximumDepth,maximumSliceMs=Totals.maximumSliceMs,lastSliceMs=Totals.lastSliceMs};
    public void Dispose(){SceneManager.sceneLoaded-=Loaded;pending.Clear();queued.Clear();priorityStack.Clear();sceneStack.Clear();sceneRoots.Clear();scenes.Clear();}
}
