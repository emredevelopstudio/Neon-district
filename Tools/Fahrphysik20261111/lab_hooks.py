import sys
from patchlib import Patch
root=sys.argv[1]
d=Patch(root+"/Assets/Scripts/PrototypeCarController.DriftRecovery.cs")
d.rep("    internal float HighSpeedSlideWeight => DriftAidsReleased ? DevelopedSlideWeight : 0f;",
      "    internal float HighSpeedSlideWeight => DriftAidsReleased ? (NeonLabOverrides.Get(\"hsAll\", 0f) > .5f ? 1f : DevelopedSlideWeight) : 0f;")
d.rep("            float onset=m4?(arcade?14f:18f):(arcade?10f:18f);\n            float end=m4?(arcade?34f:38f):(arcade?24f:38f);",
      "            float onset=m4?(arcade?14f:NeonLabOverrides.Get(\"simOnset\", 18f)):(arcade?10f:18f);\n            float end=m4?(arcade?34f:NeonLabOverrides.Get(\"simEnd\", 38f)):(arcade?24f:38f);")
d.rep("                (arcade ? .98f : m4?.92f:.82f);",
      "                (arcade ? .98f : (m4?.92f:.82f) * NeonLabOverrides.Get(\"simFloor\", 1f));")
d.save()
print("hooks ok")
