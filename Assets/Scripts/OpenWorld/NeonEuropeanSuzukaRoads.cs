using System.Collections.Generic;
using UnityEngine;

// Navigation reads the same metre-scale survey as the physical circuit.
// Only the access/pit endpoints form junctions: the figure-eight crossover
// keeps its independent heights and can never become a road connection.
public static partial class NeonEuropeanRoadNetwork
{
    private static void AddSuzukaRoads(List<Spec> specs)
    {
        Vector3[] Section(float from, float to)
        {
            int count = Mathf.Max(1, Mathf.CeilToInt((to - from) / 5f));
            var result = new Vector3[count + 1];
            for (int i = 0; i <= count; i++) result[i] = NeonSuzukaCircuit.Point(Mathf.Lerp(from, to, i / (float)count));
            return result;
        }
        float join = NeonSuzukaCircuit.AccessJoinStation;
        float pitStart = NeonSuzukaCircuit.PitStart, pitEnd = NeonSuzukaCircuit.PitEnd;
        Add(specs, "suzuka:access", NeonSuzukaCircuit.AccessLine, 10f, 1, false, RoadKind.Access, 1.75f);
        Add(specs, "suzuka:pit", NeonSuzukaCircuit.PitLine, 8f, 1, true, RoadKind.Pit, 0f);
        Add(specs, "suzuka:circuit:finish", Section(pitStart, pitEnd), 13f, 1, true, RoadKind.Circuit, 0f);
        Add(specs, "suzuka:circuit:east", Section(pitEnd, join), 13f, 1, true, RoadKind.Circuit, 0f);
        Add(specs, "suzuka:circuit:west", Section(join, NeonSuzukaCircuit.Length + pitStart), 13f, 1, true, RoadKind.Circuit, 0f);
    }
}
