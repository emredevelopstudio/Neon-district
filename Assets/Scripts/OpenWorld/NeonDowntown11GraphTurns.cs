using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Unapproved, lane-contained turn proposals. Right turns use a gentle lateral
/// transition inside the marked lane, a common-radius quarter, and a return.
/// Radius follows the actual controller's profiles at a declared design speed.
/// No vehicle settings, road surface, source IDs or traffic permissions change.
/// </summary>
public static class NeonDowntown11GraphTurns
{
    [Flags]
    public enum CurveLimitation { None = 0, InsufficientApproachSpace = 1, BelowVehicleRadius = 2, NonForwardTangents = 4 }
    public const float DesignSpeedKmh = 15f;
    public const float DesignMaximumSteeringAngle = 29f;
    public const float DesignSteeringSensitivity = .00016f; // largest current handling preset
    public const float DesignSteeringCommand = .90f; // reserve ten percent for tracking corrections
    public static readonly float RequiredVehicleCenterRadius = VehicleCenterRadius();

    private static float VehicleCenterRadius()
    {
        float angle = DesignMaximumSteeringAngle * DesignSteeringCommand /
            (1f + DesignSteeringSensitivity * DesignSpeedKmh * DesignSpeedKmh);
        float radius = 0f;
        foreach (string id in new[] { "bmw", "bmw_m4_f82", "bmw_m4_g82", "c63_coupe" })
        {
            var p = PrototypeCarController.ProfileForVehicle(id);
            float rearRadius = p.wheelbase / Mathf.Tan(angle * Mathf.Deg2Rad);
            // Curves locate the car origin, not the rear axle. The existing
            // chassis BoxCollider is centred at local X/Z=0 (scene source).
            float rearOffset = p.wheelbase * .5f - p.axleCenterZ;
            radius = Mathf.Max(radius, Mathf.Sqrt(rearRadius * rearRadius + rearOffset * rearOffset));
        }
        return radius;
    }

    public sealed class Section
    {
        public readonly Vector3 Start, ControlA, ControlB, End;
        public readonly IReadOnlyList<Vector3> Controls;
        private readonly Vector3[] velocityControls, accelerationControls;
        internal Section(Vector3 start, Vector3 a, Vector3 b, Vector3 end) : this(new[]{start,a,b,end}) { }
        internal Section(Vector3[] controls)
        {
            Controls=Array.AsReadOnly(controls); Start=controls[0]; End=controls[controls.Length-1];
            ControlA=controls[1]; ControlB=controls[controls.Length-2];
            velocityControls=Derivative(controls); accelerationControls=Derivative(velocityControls);
        }
        private static Vector3[] Derivative(Vector3[] controls)
        {
            int n=controls.Length-1; var result=new Vector3[n];
            for(int i=0;i<n;i++) result[i]=n*(controls[i+1]-controls[i]);
            return result;
        }
        private static Vector3 Evaluate(IReadOnlyList<Vector3> controls,float fraction)
        {
            float t=Mathf.Clamp01(fraction),u=1f-t; int n=controls.Count-1,coefficient=1; Vector3 p=Vector3.zero;
            for(int i=0;i<=n;i++)
            {
                p+=controls[i]*(coefficient*Mathf.Pow(u,n-i)*Mathf.Pow(t,i));
                if(i<n) coefficient=coefficient*(n-i)/(i+1);
            }
            return p;
        }
        public Vector3 Point(float t)=>Evaluate(Controls,t);
        public Vector3 Tangent(float t)=>Evaluate(velocityControls,t);
        internal Vector3 Acceleration(float t)=>Evaluate(accelerationControls,t);
        public float SignedCurvature(float t)
        {
            Vector3 v=Tangent(t); return Vector3.Cross(v,Acceleration(t)).y / Mathf.Pow(v.sqrMagnitude,1.5f);
        }
    }
    public sealed class Curve
    {
        public readonly IReadOnlyList<Vector3> Samples;
        public readonly IReadOnlyList<Section> Sections;
        // Controls here are the first/last section's outer controls, not one
        // replacement cubic for the entire composite curve. Use Point/Tangent.
        public readonly Vector3 Start, ControlA, ControlB, End;
        public readonly float IncomingTrim, OutgoingTrim, SweptLaneWidth, MinimumSampledRadiusMetres;
        public readonly bool HasForwardTangents, FitsAvailableLaneRuns, ApproachTrimWasLimited;
        public readonly CurveLimitation Limitations;
        // Kinematics only; asphalt/collider clearance and legal permission are separate.
        public bool HasSupportedKinematics => Limitations == CurveLimitation.None;
        private readonly float[] lengths;
        private readonly float totalLength;
        public bool IsValidatedTrafficRule => false;
        internal Curve(Section[] sections, float incomingTrim, float outgoingTrim, float width,
            bool validTangents, bool fitsRuns, bool trimLimited = false)
        {
            Sections = Array.AsReadOnly(sections); lengths = new float[sections.Length];
            Start = sections[0].Start; ControlA = sections[0].ControlA;
            End = sections[sections.Length-1].End; ControlB = sections[sections.Length-1].ControlB;
            IncomingTrim = incomingTrim; OutgoingTrim = outgoingTrim; SweptLaneWidth = width;
            HasForwardTangents = validTangents; ApproachTrimWasLimited = trimLimited;
            float minimum = float.PositiveInfinity, total = 0f;
            for (int s = 0; s < sections.Length; s++)
            {
                Section section = sections[s]; Vector3 previous = section.Start;
                for (int i = 0; i <= 128; i++)
                {
                    float t = i / 128f; Vector3 current = section.Point(t);
                    if (i > 0) lengths[s] += Vector3.Distance(previous, current);
                    previous = current;
                    Vector3 velocity = section.Tangent(t), acceleration = section.Acceleration(t);
                    float cross = Vector3.Cross(velocity, acceleration).magnitude;
                    if (cross > .00001f) minimum = Mathf.Min(minimum, Mathf.Pow(velocity.sqrMagnitude, 1.5f) / cross);
                }
                total += lengths[s];
            }
            totalLength = total; MinimumSampledRadiusMetres = minimum;
            bool radiusInsufficient = minimum < RequiredVehicleCenterRadius - .001f;
            // Only a genuinely shortened approach may explain/exempt a radius
            // deficit. An unshortened curve remains FitsAvailableLaneRuns=true
            // so the independent audit still rejects a geometry defect there.
            FitsAvailableLaneRuns = fitsRuns && !(trimLimited && radiusInsufficient);
            Limitations = (FitsAvailableLaneRuns ? CurveLimitation.None : CurveLimitation.InsufficientApproachSpace) |
                (radiusInsufficient ? CurveLimitation.BelowVehicleRadius : CurveLimitation.None) |
                (validTangents ? CurveLimitation.None : CurveLimitation.NonForwardTangents);
            var samples = new Vector3[sections.Length * 32 + 1];
            for (int i = 0; i < samples.Length; i++) samples[i] = Point(i / (float)(samples.Length-1));
            Samples = Array.AsReadOnly(samples);
        }
        private int Locate(float fraction, out float local)
        {
            float distance = Mathf.Clamp01(fraction) * totalLength;
            for (int i = 0; i < lengths.Length; i++)
            {
                if (distance <= lengths[i] || i == lengths.Length-1)
                { local = lengths[i] > .000001f ? Mathf.Clamp01(distance/lengths[i]) : 0f; return i; }
                distance -= lengths[i];
            }
            local = 1f; return lengths.Length-1;
        }
        public Vector3 Point(float fraction)
        { int section = Locate(fraction, out float t); return Sections[section].Point(t); }
        public Vector3 Tangent(float fraction)
        { int section = Locate(fraction, out float t); return Sections[section].Tangent(t); }
    }

    internal static Curve Build(NeonDowntown11Graph.LaneRun from, NeonDowntown11Graph.LaneRun to,
        NeonDowntown11Graph.Lane incoming, NeonDowntown11Graph.Lane outgoing, float fromRoadWidth, float toRoadWidth)
    {
        Vector3 a = (from.End-from.Start).normalized, b = (to.End-to.Start).normalized;
        float width = Mathf.Max(incoming.Width, outgoing.Width);
        if (Vector3.Cross(a, b).y > .99f)
        {
            // Available painted lane strips are 5 m on city streets/avenues,
            // 7 m on ground axes, and 4 m on the local street. A full 3.4 m
            // envelope keeps 0.1 m from the inner marking; never cross it.
            float offsetIn = fromRoadWidth == 20f ? 7.5f : fromRoadWidth == 14f || fromRoadWidth == 16f ? 3.5f : fromRoadWidth == 8f ? 2f : 2.5f;
            float offsetOut = toRoadWidth == 20f ? 7.5f : toRoadWidth == 14f || toRoadWidth == 16f ? 3.5f : toRoadWidth == 8f ? 2f : 2.5f;
            float innerIn = incoming.IndexFromCenter * 5f + width*.5f + .1f;
            float innerOut = outgoing.IndexFromCenter * 5f + width*.5f + .1f;
            // At an 8 m local street, both approaches use the inner lane envelope;
            // retaining 3.5 m on the wider return would cut its inside corner.
            float shiftIn = fromRoadWidth >= 14f && fromRoadWidth != 20f && toRoadWidth != 8f ? 0f : Mathf.Max(0f, offsetIn-innerIn);
            float shiftOut = toRoadWidth >= 14f && toRoadWidth != 20f && fromRoadWidth != 8f ? 0f : Mathf.Max(0f, offsetOut-innerOut);
            Vector3 rightIn = new Vector3(a.z,0f,-a.x), rightOut = new Vector3(b.z,0f,-b.x);
            Vector3 shiftedIn = from.End-rightIn*shiftIn, shiftedOut = to.Start-rightOut*shiftOut;
            // Cubic quarter has a minimum curvature radius 0.992 of its
            // nominal radius. The 1% compensation covers that representation.
            float radius = RequiredVehicleCenterRadius / .99f;
            Vector3 delta = shiftedOut-shiftedIn;
            float quarterIn = radius-Vector3.Dot(delta,a), quarterOut = radius-Vector3.Dot(delta,b);
            // Quintic blends have zero entry curvature and match quarter curvature.
            // A three-metre blend also supplies curvature continuity with zero shift.
            float blendIn = shiftIn > .001f ? Mathf.Sqrt(8f*shiftIn*RequiredVehicleCenterRadius) : 3f;
            float blendOut = shiftOut > .001f ? Mathf.Sqrt(8f*shiftOut*RequiredVehicleCenterRadius) : 3f;
            float trimIn = quarterIn+blendIn, trimOut = quarterOut+blendOut;
            if (quarterIn > 0f && quarterOut > 0f && trimIn <= Vector3.Distance(from.Start,from.End)*.45f &&
                trimOut <= Vector3.Distance(to.Start,to.End)*.45f)
            {
                Vector3 start = from.End-a*trimIn, end = to.Start+b*trimOut;
                Vector3 q0 = shiftedIn-a*quarterIn, q3 = shiftedOut+b*quarterOut;
                var quarter = new Section(q0,q0+a*(radius*.55228475f),q3-b*(radius*.55228475f),q3);
                var sections = new List<Section> {
                    Blend(start,q0,a,blendIn,0f,quarter.SignedCurvature(0f)),
                    quarter,
                    Blend(q3,end,b,blendOut,quarter.SignedCurvature(1f),0f)
                };
                return new Curve(sections.ToArray(),trimIn,trimOut,width,true,true);
            }
            // A short dead-end stub cannot host a proper approach. Preserve the
            // surveyed endpoint candidate, explicitly unavailable for driving.
            return Basic(from,to,width,fromRoadWidth,toRoadWidth,false);
        }
        return Basic(from,to,width,fromRoadWidth,toRoadWidth,true);
    }

    private static Section Blend(Vector3 start,Vector3 end,Vector3 direction,float length,float initialCurvature,float finalCurvature)
    {
        Vector3 right=new Vector3(direction.z,0f,-direction.x);
        // Uniform longitudinal controls keep endpoint speed equal to length.
        // Quintic second derivatives are 20*(P2-2P1+P0), and likewise at the end.
        return new Section(new[]{start,start+direction*(length/5f),
            start+direction*(2f*length/5f)+right*(initialCurvature*length*length/20f),
            end-direction*(2f*length/5f)+right*(finalCurvature*length*length/20f),
            end-direction*(length/5f),end});
    }
    private static Curve Basic(NeonDowntown11Graph.LaneRun from, NeonDowntown11Graph.LaneRun to,
        float width,float fromRoadWidth,float toRoadWidth,bool fitsRuns)
    {
        Vector3 a=(from.End-from.Start).normalized,b=(to.End-to.Start).normalized;
        float preferred=Mathf.Max(fromRoadWidth,toRoadWidth)*.5f+2f;
        float trimIn=Mathf.Min(preferred,Vector3.Distance(from.Start,from.End)*.45f);
        float trimOut=Mathf.Min(preferred,Vector3.Distance(to.Start,to.End)*.45f);
        Vector3 start=from.End-a*trimIn,end=to.Start+b*trimOut;
        float first=Vector3.Dot(end-start,a),last=Vector3.Dot(end-start,b);
        bool straight=Vector3.Dot(a,b)>.99f;
        float ha=straight?first/3f:Mathf.Max(.001f,first*.55228475f);
        float hb=straight?ha:Mathf.Max(.001f,last*.55228475f);
        bool valid=straight?ha>.001f:first>.001f&&last>.001f;
        // Straight continuations may be shortened harmlessly. Curved approaches
        // become unavailable only if the shortening defeats the vehicle radius.
        bool limited = !fitsRuns || trimIn < preferred-.001f || trimOut < preferred-.001f;
        return new Curve(new[]{new Section(start,start+a*ha,end-b*hb,end)},trimIn,trimOut,width,valid,fitsRuns,limited);
    }
}
