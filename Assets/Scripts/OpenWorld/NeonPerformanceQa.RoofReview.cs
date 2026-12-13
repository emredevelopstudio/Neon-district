using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

public sealed partial class NeonPerformanceQa
{
    bool roofReviewPose;
    Vector3 roofReviewPosition;
    Quaternion roofReviewRotation;
    void ApplyRoofReviewPose(){if(roofReviewPose&&live!=null)live.transform.SetPositionAndRotation(roofReviewPosition,roofReviewRotation);}
    [Serializable] sealed class RoofReviewView {public string file;public bool night,candidate;public int angle;public Vector3 position,euler;}
    [Serializable] sealed class RoofReviewViews {public List<RoofReviewView> views=new List<RoofReviewView>();}
    IEnumerator CaptureRoofReview()
    {
        var lighting=FindFirstObjectByType<NeonCityLighting>();Require(lighting!=null,"Roof review lighting unavailable");
        bool originalNight=lighting.IsNight;var originalPosition=live.transform.position;var originalRotation=live.transform.rotation;
        var views=new RoofReviewViews();
        try
        {
            foreach(bool night in new[]{false,true})
            {
                lighting.SetNight(night);
                for(int frame=0;frame<36;frame++)yield return EndFrame;
                for(int angle=0;angle<4;angle++)
                {
                    roofReviewPose=true;
                    roofReviewPosition=angle==0?originalPosition:car.transform.position+car.transform.TransformDirection(
                        angle==1?new Vector3(5,2.3f,8):angle==2?new Vector3(-5,2.3f,-8):new Vector3(18,12,-18));
                    roofReviewRotation=angle==0?originalRotation:Quaternion.LookRotation(car.transform.position+Vector3.up*.65f-roofReviewPosition);
                    foreach(bool candidate in new[]{false,true})
                    {
                        NeonRoofShadowGuard.SetForDiagnostic(candidate);
                        for(int frame=0;frame<10;frame++)yield return EndFrame;
                        string file="Roof-review-"+(night?"Night":"Day")+"-"+angle.ToString("D2")+"-"+(candidate?"Candidate":"Original")+".png";
                        Require(CaptureFramebuffer(file),"Roof multi-view capture failed");
                        views.views.Add(new RoofReviewView{file=file,night=night,candidate=candidate,angle=angle,position=roofReviewPosition,euler=roofReviewRotation.eulerAngles});
                    }
                }
            }
        }
        finally
        {
            roofReviewPose=false;NeonRoofShadowGuard.SetForDiagnostic(false);lighting.SetNight(originalNight);
            live.transform.SetPositionAndRotation(originalPosition,originalRotation);
            File.WriteAllText(Path.Combine(output,"Roof-review-views.json"),JsonUtility.ToJson(views,true));
        }
    }
}
