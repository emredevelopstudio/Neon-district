using UnityEngine;

// A single compact subtitle card for both career chapters. Width and measured height
// include the safe area and the current font so longer dialogue remains readable.
internal static class NeonCareerCaption
{
    static GUIStyle body,header,action;
    static GUIStyle objectiveTitle, objectiveText, objectiveDistance, compactObjective;
    static GUIStyle activityTitle, activityDetail;

    internal static void DrawObjective(string title, string instruction, string distance, NeonCareerHud.Layout layout)
    {
        NeonGarageMenuTheme.Initialize();
        if (objectiveTitle == null)
        {
            objectiveTitle = new GUIStyle(NeonGarageMenuTheme.Small) { fontStyle = FontStyle.Bold };
            objectiveText = new GUIStyle(NeonGarageMenuTheme.Body) { wordWrap = true, alignment = TextAnchor.UpperLeft, clipping = TextClipping.Clip };
            objectiveDistance = new GUIStyle(NeonGarageMenuTheme.Small) { alignment = TextAnchor.UpperRight };
            compactObjective = new GUIStyle(NeonGarageMenuTheme.Small) { wordWrap = false, clipping = TextClipping.Clip };
        }

        float scale = layout.Scale;
        var panel = layout.Objective;
        float padding = 11f * scale;
        if (panel.width <= 2f * padding) return;
        objectiveTitle.fontSize = objectiveDistance.fontSize = compactObjective.fontSize = Mathf.RoundToInt(12f * scale);
        objectiveText.fontSize = Mathf.RoundToInt(15f * scale);
        float distanceWidth = distance == null ? 0f : Mathf.Min(.32f * panel.width, objectiveDistance.CalcSize(new GUIContent(distance)).x + padding);
        float textWidth = Mathf.Max(1f, panel.width - 2f * padding - distanceWidth);
        GUI.DrawTexture(panel, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0, new Color(.045f, .09f, .098f, .81f), 0, 6f * scale);
        NeonGarageMenuTheme.Fill(new Rect(panel.x, panel.y + 6f * scale, 2f * scale, panel.height - 12f * scale),
            new Color(.59f, .80f, .69f));
        float textTop = panel.y + 6f * scale;
        if (layout.Compact)
        {
            var row = new Rect(panel.x + padding, textTop, textWidth, 18f * scale);
            string next = string.IsNullOrEmpty(instruction) ? title : instruction;
            GUI.Label(row, Fit(next, compactObjective, textWidth), compactObjective);
            if (distance != null) GUI.Label(new Rect(row.xMax, row.y, distanceWidth, row.height), distance, objectiveDistance);
            return;
        }

        var heading = new Rect(panel.x + padding, textTop, panel.width - 2f * padding, 17f * scale);
        NeonGarageMenuTheme.Label(heading, title, objectiveTitle, new Color(.75f, .91f, .83f));
        float textHeight = panel.yMax - heading.yMax - padding * .5f;
        GUI.Label(new Rect(heading.x, heading.yMax, textWidth, textHeight), instruction, objectiveText);
        if (distance != null)
            GUI.Label(new Rect(heading.xMax - distanceWidth, heading.yMax, distanceWidth, textHeight), distance, objectiveDistance);
    }

    internal static void ActivityLabel(Rect rect, string text, float scale, bool title = false, Color? tint = null)
    {
        NeonGarageMenuTheme.Initialize();
        activityTitle ??= new GUIStyle(NeonGarageMenuTheme.Body);
        activityDetail ??= new GUIStyle(NeonGarageMenuTheme.Small);
        var style = title ? activityTitle : activityDetail;
        style.fontSize = Mathf.Max(1, Mathf.RoundToInt((title ? 20f : 15f) * scale));
        NeonGarageMenuTheme.Label(rect, text, style, tint);
    }

    private static string Fit(string text, GUIStyle style, float width)
    {
        text = NeonLanguage.T(text); // translate before cutting, a cut text has no translation
        if (style.CalcSize(new GUIContent(text)).x <= width) return text;
        int low = 0, high = text.Length;
        while (low < high)
        {
            int next = (low + high + 1) / 2;
            if (style.CalcSize(new GUIContent(text.Substring(0, next) + "…")).x <= width) low = next;
            else high = next - 1;
        }
        return text.Substring(0, low) + "…";
    }

    private static void PrepareCaption(float scale)
    {
        NeonGarageMenuTheme.Initialize();
        if(body==null){
            body=new GUIStyle(NeonGarageMenuTheme.Body){wordWrap=true,alignment=TextAnchor.UpperLeft,padding=new RectOffset()};
            header=new GUIStyle(NeonGarageMenuTheme.Small){fontStyle=FontStyle.Bold,padding=new RectOffset()};
            action=new GUIStyle(header){alignment=TextAnchor.UpperRight,fontStyle=FontStyle.Normal};
        }
        body.fontSize=Mathf.RoundToInt(15*scale);header.fontSize=action.fontSize=Mathf.RoundToInt(10*scale);
    }

    internal static float PromptInset(string words)
    {
        if (string.IsNullOrEmpty(words)) return 0f;
        float scale = Mathf.Clamp(Screen.height / 900f, .8f, 1.25f);
        PrepareCaption(scale);
        float width = Mathf.Min(470f * scale, Screen.safeArea.width * .72f) - 24f * scale;
        return body.CalcHeight(new GUIContent(NeonMeetingPresentation.DisplayText(words)), Mathf.Max(1f, width)) + 44f * scale;
    }

    internal static void Draw(string name,string words,string shortcut)
    {
        float scale=Mathf.Clamp(Screen.height/900f,.80f,1.25f);
        PrepareCaption(scale);
        float width=Mathf.Min(470*scale,Screen.safeArea.width*.72f),pad=12*scale;
        var content=new GUIContent(NeonMeetingPresentation.DisplayText(words));float line=body.CalcHeight(content,width-2*pad);
        var rect=new Rect(Screen.safeArea.center.x-width*.5f,Screen.height-Screen.safeArea.yMax+12*scale,width,line+32*scale);
        GUI.DrawTexture(rect,Texture2D.whiteTexture,ScaleMode.StretchToFill,true,0,new Color(.045f,.09f,.098f,.81f),0,6*scale);
        NeonGarageMenuTheme.Fill(new Rect(rect.x,rect.y+7*scale,2*scale,rect.height-14*scale),new Color(.59f,.80f,.69f));
        var top=new Rect(rect.x+pad,rect.y+5*scale,width-2*pad,16*scale);
        NeonGarageMenuTheme.Label(top,name,header,new Color(.75f,.91f,.83f));
        if(!string.IsNullOrEmpty(shortcut))NeonGarageMenuTheme.Label(top,shortcut,action,new Color(.76f,.83f,.82f));
        GUI.Label(new Rect(top.x,rect.y+21*scale,top.width,line+4*scale),content,body);
    }
}
