import sys
p = sys.argv[1]
s = open(p, encoding='utf-8').read()

def rep(a, b):
    global s
    assert s.count(a) == 1, a[:90]
    s = s.replace(a, b)

# call per frame after the model rules
rep('''        UpdateModelRules(id);''', '''        UpdateModelRules(id);
        UpdateRedLamps();''')

# clear on rebuild
rep('''        darkened.Clear(); stateDark.Clear(); rulesBuilt = false; nextRuleTry = 0f; positionProbe = null;''',
    '''        darkened.Clear(); stateDark.Clear(); rulesBuilt = false; nextRuleTry = 0f; positionProbe = null;
        foreach (var lamp in redLamps.Values) if (lamp.renderer != null && lamp.applied) lamp.renderer.SetPropertyBlock(null, lamp.index);
        redLamps.Clear(); nextRedScan = 0f;''')

code = r'''
    // ---- Tail and brake light colour/brightness (all cars) ---------------
    // Real tail lamps glow deep red; brake lamps are several times brighter
    // (tail 4-12 cd, brake 60-185 cd) and still red. The lamp data of the
    // models use very different levels and partly orange brake colours
    // (e.g. emission 4/.45/.25), which ACES turns orange-yellow. Every red
    // lamp segment gets a pure deep red: tail at one level for all cars,
    // segments that brighten or appear with the brake at about double.
    sealed class RedLamp { public Renderer renderer; public int index; public string prop; public float tailPeak; public bool litWithoutBrake, applied; public MaterialPropertyBlock block; }
    readonly Dictionary<(Renderer, int), RedLamp> redLamps = new Dictionary<(Renderer, int), RedLamp>();
    float nextRedScan;
    const float TailLevel = .9f, BrakeLevel = 1.9f;

    static bool RedEmission(Color e) => e.maxColorComponent > .02f && e.r > 3f * e.g && e.r > 3f * e.b && e.r >= e.maxColorComponent;

    bool Managed(Renderer r, int index)
    {
        foreach (var (dr, di) in darkened) if (dr == r && di == index) return true;
        foreach (var tg in texGuides) if (tg.renderer == r && tg.index == index) return true;
        return false;
    }

    void UpdateRedLamps()
    {
        if (Time.unscaledTime >= nextRedScan)
        {
            nextRedScan = Time.unscaledTime + 1f;
            foreach (var r in GetComponentsInChildren<MeshRenderer>())
            {
                if (r.name.EndsWith(" exact light guide") || r.name.EndsWith(" exact light element") || r.name.EndsWith(" LCI light bars") || r.name.EndsWith(" unlit chamber") || r.name.EndsWith(" LCI reverse light")) continue;
                var mats = r.sharedMaterials;
                for (int i = 0; i < mats.Length; i++)
                {
                    if (redLamps.ContainsKey((r, i)) || mats[i] == null) continue;
                    if (!RedEmission(LiveEmission(mats[i])) || Managed(r, i)) continue;
                    bool urp = mats[i].HasProperty("_EmissionColor") && mats[i].IsKeywordEnabled("_EMISSION");
                    redLamps[(r, i)] = new RedLamp { renderer = r, index = i, prop = urp ? "_EmissionColor" : "emissiveFactor", block = new MaterialPropertyBlock() };
                }
            }
        }
        bool braking = lamps.BrakeLightsOn;
        foreach (var lamp in redLamps.Values)
        {
            if (lamp.renderer == null) continue;
            var mats = lamp.renderer.sharedMaterials;
            Color e = lamp.index < mats.Length && mats[lamp.index] != null ? LiveEmission(mats[lamp.index]) : Color.black;
            if (!RedEmission(e))
            {
                // Not lit (or not red at the moment): leave the material as it is.
                if (lamp.applied) { lamp.renderer.SetPropertyBlock(null, lamp.index); lamp.applied = false; }
                continue;
            }
            float peak = e.maxColorComponent, level;
            if (!braking)
            {
                lamp.litWithoutBrake = true;
                lamp.tailPeak = lamp.tailPeak <= 0f ? peak : Mathf.Min(lamp.tailPeak, peak);
                level = TailLevel;
            }
            else if (lamp.litWithoutBrake && lamp.tailPeak > 0f)
                level = peak > lamp.tailPeak * 1.15f ? BrakeLevel : TailLevel;   // shared tail/brake segment brightens, tail-only stays
            else
                level = BrakeLevel;                                                 // segment that only lights with the brake
            lamp.block.SetColor(lamp.prop, new Color(1f, .012f, .006f) * level);
            lamp.renderer.SetPropertyBlock(lamp.block, lamp.index);
            lamp.applied = true;
        }
    }
'''
anchor = '''    // ---- Model rules: real lamp signature per vehicle -------------------'''
assert s.count(anchor) == 1
s = s.replace(anchor, code + '\n' + anchor)

# light guides: brake at the same level as the lamp segments
rep('''float level = g.gain * (red ? .85f * Mathf.Clamp(ratio, 1f, 2f)''', '''float level = g.gain * (red ? (ratio > 1.15f ? BrakeLevel : TailLevel)''')
rep('''block.SetColor("_BaseColor", new Color(1f, .012f, .006f) * (brakeOn ? 2.1f : 1.35f) * g.gain);''',
    '''block.SetColor("_BaseColor", new Color(1f, .012f, .006f) * (brakeOn ? BrakeLevel + .4f : TailLevel + .45f) * g.gain);''')
open(p, 'w', encoding='utf-8', newline='\n').write(s)
print('ok')
