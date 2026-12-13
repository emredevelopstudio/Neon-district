using System.Runtime.CompilerServices;

// The separate Unity Editor assembly validates runtime calibration without
// making the production powertrain API public.
[assembly: InternalsVisibleTo("Assembly-CSharp-Editor")]
