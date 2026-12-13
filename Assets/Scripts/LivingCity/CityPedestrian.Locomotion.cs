using UnityEngine;

namespace NeonDistrict.LivingCity
{
    public sealed partial class CityPedestrian
    {
        static readonly int Pace = Animator.StringToHash("Pace");
        static readonly int Cycle = Animator.StringToHash("Cycle");
        static RuntimeAnimatorController streetController;
        static Camera observer;
        static int observerFrame = -1;
        Animator streetAnimator;
        Transform chest, head, leftShoulder, rightShoulder;
        Leg leftFoot, rightFoot;
        float cycle, stride, approachSpeed, bodyYaw, gazeUntil, nextGlance;
        Vector3 gazeTarget;
        int anticipatedTurn=-1;
        bool posed, hasFrontage;
        Vector3 frontage;
        Renderer nearSkin;

        void FindFrontage()
        {
            hasFrontage=false;
            if(!NeonMapUrbanLayout.Ready) return;
            var origin=new Vector2(transform.position.x,transform.position.z);
            float nearest=20f*20f;
            var buildings=NeonMapUrbanLayout.Shared.Buildings;
            for(int i=0;i<buildings.Count;i++)
            {
                var b=buildings[i];
                if(!b.Placed)continue;
                Vector2 face=b.Center+b.Front*(b.Size.y*.5f);
                float squared=(face-origin).sqrMagnitude;
                if(squared>=nearest)continue;
                nearest=squared;hasFrontage=true;
                frontage=new Vector3(face.x,transform.position.y+1.55f,face.y);
            }
        }

        void BindLocomotion()
        {
            if (!streetController) streetController=Resources.Load<RuntimeAnimatorController>("CityPedestrianMotion/StreetWalk");
            if (!streetController) return;
            Transform[] bones=figure.GetComponentsInChildren<Transform>(true);
            Transform Bone(string id) => System.Array.Find(bones,b=>b.name==id);
            nearSkin=figure.GetComponentInChildren<SkinnedMeshRenderer>(true);
            head=Bone("head"); chest=Bone("spine_03");
            leftShoulder=Bone("upperarm_l"); rightShoulder=Bone("upperarm_r");
            leftFoot=new Leg(Bone("thigh_l"),Bone("calf_l"),Bone("foot_l"));
            rightFoot=new Leg(Bone("thigh_r"),Bone("calf_r"),Bone("foot_r"));
            bodyAnimation.Stop(); bodyAnimation.enabled=false;
            streetAnimator=bodyAnimation.GetComponent<Animator>();
            if (!streetAnimator) streetAnimator=bodyAnimation.gameObject.AddComponent<Animator>();
            streetAnimator.applyRootMotion=false;
            streetAnimator.cullingMode=AnimatorCullingMode.CullUpdateTransforms;
            streetAnimator.runtimeAnimatorController=streetController;
            ResetGait();
        }

        void ResetGait()
        {
            approachSpeed=bodyYaw=gazeUntil=0; posed=false; anticipatedTurn=-1;
            cycle=Mathf.Repeat((wardrobe+1)*.618034f,1);
            stride=0; nextGlance=Time.time+2+cycle*5;
            leftFoot.planted=rightFoot.planted=false;
            // Four stable identities: strolling, everyday walk, brisk walk and an occasional jogger.
            switch (Mix((uint)wardrobe+1)%8)
            {
                case 0: case 1: preferredPace=.83f; break;
                case 5: case 6: preferredPace=1.57f; break;
                case 7: preferredPace=2.43f; break;
                default: preferredPace=1.24f; break;
            }
        }

        void AdvanceGait(float dt)
        {
            AlignFigure(dt);
            float speed=Speed/Mathf.Max(.8f,figureScale);
            streetAnimator.SetFloat(Pace,speed,.13f,dt);
            float blended=streetAnimator.GetFloat(Pace);
            // A normalized cycle advances by distance divided by that cycle's actual stride length.
            float walkStride=1.204f*2f, briskStride=1.574f*(52f/30f), jogStride=2.593f*(44f/30f);
            stride=blended<1.574f ? Mathf.Lerp(walkStride,briskStride,Mathf.InverseLerp(1.204f,1.574f,blended))
                : Mathf.Lerp(briskStride,jogStride,Mathf.InverseLerp(1.574f,2.593f,blended));
            cycle=Mathf.Repeat(cycle+dt*(speed>.025f ? speed/stride : blended<.08f ? 1f/6f : 0),1);
            streetAnimator.SetFloat(Cycle,cycle);
        }

        void Notice(Vector3 point)
        {
            gazeTarget=point; gazeUntil=Time.time+1.15f;
        }

        void LateUpdate()
        {
            if (!streetAnimator || !figure || !hasFloor || path==null) return;
            if (observerFrame!=Time.frameCount) { observer=Camera.main; observerFrame=Time.frameCount; }
            if (!observer || !nearSkin || !nearSkin.isVisible || (observer.transform.position-transform.position).sqrMagnitude>24f*24f)
            { posed=false; leftFoot.planted=rightFoot.planted=false; return; }
            // The authored curves supply the base pose every visible frame.
            if (!posed) { posed=true; leftFoot.planted=rightFoot.planted=false; }
            if(segment+2<path.Length && anticipatedTurn!=segment &&
                (path[segment+1]-transform.position).sqrMagnitude<3f &&
                Vector3.Angle(path[segment+1]-path[segment],path[segment+2]-path[segment+1])>23)
            {
                anticipatedTurn=segment;
                Notice(path[segment+2]);
            }
            if (Time.time>=nextGlance && Time.time>=gazeUntil)
            {
                nextGlance=Time.time+4.5f+3.2f*animationPhase;
                if (segment+2<path.Length && (path[segment+1]-transform.position).sqrMagnitude<9)
                    Notice(path[segment+2]);
                else if(hasFrontage && (frontage-transform.position).sqrMagnitude<18f*18f) Notice(frontage);
                else Notice(transform.position+transform.forward*4+transform.right*(glanceDirection*3.2f));
            }
            float desired=0;
            if (Time.time<gazeUntil)
            {
                Vector3 towards=Vector3.ProjectOnPlane(gazeTarget-transform.position,Vector3.up);
                if(towards.sqrMagnitude>.04f) desired=Mathf.Clamp(Vector3.SignedAngle(transform.forward,towards,Vector3.up),-48,48);
            }
            bodyYaw=Mathf.MoveTowards(bodyYaw,desired,Time.deltaTime*85);
            if(chest) chest.rotation=Quaternion.AngleAxis(bodyYaw*.27f,transform.up)*chest.rotation;
            if(head) head.rotation=Quaternion.AngleAxis(bodyYaw*.73f,transform.up)*head.rotation;
            float arm=Mathf.Sin(cycle*Mathf.PI*2)*Mathf.Min(Speed,1.8f)*(1.8f+animationPhase*2.8f);
            if(leftShoulder) leftShoulder.rotation=Quaternion.AngleAxis(arm,transform.right)*leftShoulder.rotation;
            if(rightShoulder) rightShoulder.rotation=Quaternion.AngleAxis(-arm,transform.right)*rightShoulder.rotation;
            leftFoot.Place(this); rightFoot.Place(this);
        }

        struct Leg
        {
            readonly Transform hip,knee,ankle;
            Vector3 anchor;
            public bool planted;
            public Leg(Transform hip,Transform knee,Transform ankle)
            {this.hip=hip;this.knee=knee;this.ankle=ankle;anchor=default;planted=false;}

            public void Place(CityPedestrian actor)
            {
                if(!ankle || !knee || !hip || !actor.privateWalkway) return;
                Vector3 origin=ankle.position;
                if(!actor.privateWalkway.Raycast(new Ray(origin+Vector3.up*.28f,Vector3.down),out var hit,.65f) || hit.normal.y<.75f)
                {planted=false;return;}
                float sole=.069f*actor.figureScale;
                float clearance=Vector3.Dot(origin-hit.point,hit.normal)-sole;
                if(clearance>.042f || (planted && (origin-anchor).sqrMagnitude>.115f*.115f)) planted=false;
                if(!planted && clearance<.013f){anchor=origin-hit.normal*clearance;planted=true;}
                if(!planted && clearance>=0) return;
                var target=planted ? anchor : origin-hit.normal*clearance;
                var a=hip.position; var b=knee.position; var c=ankle.position;
                float upper=(b-a).magnitude, lower=(c-b).magnitude;
                Vector3 direction=(target-a).normalized;
                float reach=Mathf.Clamp((target-a).magnitude,Mathf.Abs(upper-lower)+.001f,upper+lower-.0001f);
                float along=(upper*upper+reach*reach-lower*lower)/(2*reach);
                var bend=Vector3.ProjectOnPlane(b-a,direction);
                if(bend.sqrMagnitude<1e-8f) bend=Vector3.ProjectOnPlane(actor.transform.forward,direction);
                Vector3 solved=a+direction*along+bend.normalized*Mathf.Sqrt(Mathf.Max(0,upper*upper-along*along));
                Quaternion footRotation=ankle.rotation;
                var thighTurn=Quaternion.FromToRotation(b-a,solved-a);
                hip.rotation=thighTurn*hip.rotation;
                // Sam's feet are independently animated children of the rig root.
                // The shin inherits the thigh rotation, the shoe needs its own world-space target.
                knee.rotation=Quaternion.FromToRotation(thighTurn*(c-b),target-knee.position)*knee.rotation;
                ankle.position=target;
                ankle.rotation=Quaternion.FromToRotation(Vector3.up,hit.normal)*footRotation;
            }
        }
    }
}
