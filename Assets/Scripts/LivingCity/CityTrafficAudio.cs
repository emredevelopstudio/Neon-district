using UnityEngine;

namespace NeonDistrict.LivingCity
{
    // Shared 3D loops and a global short-horn budget. NPCs have no engine-RPM telemetry;
    // speed and submitted throttle produce an explicitly approximate engine pitch.
    public static class CityTrafficAudio
    {
        static AudioClip engine;
        static float hornUntilA,hornUntilB;
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset(){engine=null;hornUntilA=hornUntilB=0;}
        public static bool TryHorn(){float now=Time.time;if(now>=hornUntilA){hornUntilA=now+.45f;return true;}if(now>=hornUntilB){hornUntilB=now+.45f;return true;}return false;}
        public static AudioClip Engine()
        {
            if(engine!=null)return engine;const int rate=22050;int n=rate*2;var a=new float[n];
            for(int i=0;i<n;i++){float t=i/(float)rate;a[i]=.12f*Mathf.Sin(2*Mathf.PI*48*t)+.08f*Mathf.Sin(2*Mathf.PI*96*t)+.035f*Mathf.Sin(2*Mathf.PI*144*t);}
            engine=AudioClip.Create("Generated civilian engine loop",n,1,rate,false);engine.SetData(a,0);return engine;
        }
        public static bool ShouldHonk(bool playerAhead,bool signalStop,float gap,float speed,bool playerBraking,float blockedSeconds,float reactionSeconds,float standstillGap)
        {
            if(!playerAhead||signalStop)return false;
            bool obstruction=speed<1f&&gap<standstillGap+2f&&blockedSeconds>=reactionSeconds;
            bool cutOff=playerBraking&&speed>4f&&gap<Mathf.Max(5f,speed*.8f);
            return obstruction||cutOff;
        }
        // A prolonged, stationary queue can occasionally produce a horn; do
        // not honk at signals, pedestrians, a moving queue, or random scenery.
        public static bool ShouldHonkTraffic(bool trafficAhead,bool signalStop,float gap,float speed,float blockedSeconds,float reactionSeconds,float standstillGap)
        {
            return trafficAhead && !signalStop && speed<1f && gap<standstillGap+2f && blockedSeconds>=reactionSeconds;
        }
        public static bool TrafficAhead(Collider collider)
        {
            var motor=collider!=null ? collider.GetComponentInParent<CityNpcMotor>() : null;
            return motor!=null && motor.isActiveAndEnabled && motor.Body!=null;
        }
        public static bool PlayerAhead(Collider c, out PrototypeCarController player)
        {
            player=c!=null?c.GetComponentInParent<PrototypeCarController>():null;
            return player!=null&&player.isActiveAndEnabled;
        }
    }
}

