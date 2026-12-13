"""GPS-Ausweichsuche und zwei Schnellreisepunkte. python fix_gps.py <OpenWorld-Quellordner> <Ausgabeordner> <main|deployed>"""
import pathlib, sys
src = pathlib.Path(sys.argv[1]); out = pathlib.Path(sys.argv[2]); main = sys.argv[3] == 'main'
out.mkdir(parents=True, exist_ok=True)
def patch(name, edits):
    raw = (src / name).read_bytes().decode('utf-8-sig'); crlf = '\r\n' in raw; t = raw.replace('\r\n', '\n')
    for k, (old, new) in enumerate(edits):
        assert t.count(old) == 1, (name, k, t.count(old), old[:100])
        t = t.replace(old, new)
    (out / name).write_bytes((t.replace('\n', '\r\n') if crlf else t).encode('utf-8')); print('patched', name)

skip = "if(s.RoadGroup!=nearest.RoadGroup||s.LaneId==nearest.LaneId)continue;"
keep = "if(!byLane.TryGetValue(s.LaneId,out Snap previous)||distance<previous.Distance)"
rank = "            // Prefer driving straight on, exactly like the first destination choice.\n            if(crossing)distance+=s.SnapPenalty;\n            "
note = ("        // A target between two lanes snaps to a junction movement, which belongs to\n"
        "        // no road. If that movement cannot be reached, any existing lane or\n"
        "        // movement within the same snap radius and height may be used instead.\n"
        "        bool crossing=string.IsNullOrEmpty(nearest.RoadGroup);\n")
if main:
    edits = [
     ("return !arrival.HasValue && TryAlternativeArrival(start, destination, level, to, fastest);",
      "return !arrival.HasValue && TryAlternativeArrival(start, destination, level, to, fastest, s.Chain);"),
     ("    private bool TryAlternativeArrival(Vector3 start,Vector2 destination,TargetLevel level,Snap original,bool fastest)\n",
      "    private bool TryAlternativeArrival(Vector3 start,Vector2 destination,TargetLevel level,Snap original,bool fastest,int sourceChain)\n"),
     ("        Segment nearest=segments[original.Segment];if(string.IsNullOrEmpty(nearest.RoadGroup))return false;\n",
      "        Segment nearest=segments[original.Segment];\n" + note),
     (skip,
      "if(crossing?s.Chain==nearest.Chain:s.RoadGroup!=nearest.RoadGroup||s.LaneId==nearest.LaneId)continue;\n"
      "            // The exhausted search has just visited every reachable lane start.\n"
      "            if(crossing&&s.Chain!=sourceChain&&!ReachedBySearch(polyChains[s.Chain].Nodes[0]))continue;"),
     ("            " + keep, rank + keep),
     ("    private void AddChainPort(int node,ChainPort port)\n",
      "    private bool ReachedBySearch(int node)\n"
      "    {int slot=endpointRoutingSlots[node];return slot!=0&&compressedVisitMarks[slot-1]==searchGeneration;}\n"
      "    private void AddChainPort(int node,ChainPort port)\n"),
    ]
else:
    edits = [
     ("        if(string.IsNullOrEmpty(nearest.RoadGroup))return new List<Snap>();\n", note),
     (skip, "if(crossing?s.Chain==nearest.Chain:s.RoadGroup!=nearest.RoadGroup||s.LaneId==nearest.LaneId)continue;"),
     ("            " + keep, rank + keep),
    ]
patch('NeonGpsRoute.cs', edits)
city_targets = (
    "    // Lane centres of today's city grid, in the middle of a block and following\n"
    '    // the lane. The former points lie beside (west) and across (east) the streets.\n'
    '    public static Vector3 CityWestPosition=>new Vector3(250f,NeonOpenWorldRoads.RoadHeight+.8f,67.25f);\n'
    '    public static float CityWestHeading=>-90f;\n'
    '    public static Vector3 CityEastPosition=>new Vector3(500f,NeonOpenWorldRoads.RoadHeight+.8f,352.75f);\n'
    '    public static float CityEastHeading=>90f;\n'
)

points_edits = []
if main:
    # The navigation cache fingerprints the source bytes of the target provider.
    target_file = 'NeonMapFastTravelTargets.cs'
    (out / target_file).write_bytes((src / target_file).read_bytes())
    anchor = '    static Point[] Create()=>new[] {'
    points_edits.append((anchor, city_targets.replace('public static', 'private static') + '\n' + anchor))
    owner = ''
else:
    anchor = '    public static float RacewayHeading=>90f;\n'
    patch('NeonMapFastTravelTargets.cs', [(anchor, anchor + city_targets)])
    owner = 'NeonMapFastTravelTargets.'

points_edits.extend([
 ('new Point("city_west", "Innenstadt West", new Vector3(250f, .8f, 100f), 0f),',
  f'new Point("city_west", "Innenstadt West", NeonMapRebuildMode.Enabled?{owner}CityWestPosition:new Vector3(250f, .8f, 100f), NeonMapRebuildMode.Enabled?{owner}CityWestHeading:0f),'),
 ('new Point("city_east", "Innenstadt Ost", new Vector3(500f, .8f, 350f), 0f),',
  f'new Point("city_east", "Innenstadt Ost", NeonMapRebuildMode.Enabled?{owner}CityEastPosition:new Vector3(500f, .8f, 350f), NeonMapRebuildMode.Enabled?{owner}CityEastHeading:0f),'),
])
patch('NeonFastTravelPoints.cs', points_edits)
