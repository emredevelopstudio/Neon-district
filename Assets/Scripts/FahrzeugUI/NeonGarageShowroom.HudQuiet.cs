using System.Reflection;
using UnityEngine;

// While the vehicle menu is visible, the walking prompts of the other garage
// systems ("W/A/S/D Gehen", "O Türen · R Motor", the garage arrival notice,
// the TAB prompt under the crosshair) are made invisible. Their source files
// stay unchanged (they are pinned by the world build guards): this layer only
// swaps visual styles at runtime and restores the originals afterwards.
public sealed partial class NeonGarageShowroom
{
    private static readonly FieldInfo HintField =
        typeof(GarageFirstPerson).GetField("hintStyle", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly FieldInfo ReticleField =
        typeof(GarageFirstPerson).GetField("reticleHintStyle", BindingFlags.Instance | BindingFlags.NonPublic);

    private GUIStyle quietStyle;
    private bool walkerQuiet;
    private object savedHint, savedReticle;
    private GUIStyle quietSkinBox;
    private GUIStyleState savedBoxState;
    private bool skinQuiet;
#if UNITY_EDITOR
    private Texture2D[] savedScaledBackgrounds;
#endif

    private static Texture2D clearTexture;
    private static Texture2D Clear()
    {
        if (clearTexture != null) return clearTexture;
        clearTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.DontSave };
        clearTexture.SetPixel(0, 0, new Color(0f, 0f, 0f, 0f));
        clearTexture.Apply(false, true);
        return clearTexture;
    }

    private GUIStyle QuietStyle()
    {
        if (quietStyle != null) return quietStyle;
        quietStyle = new GUIStyle { fixedWidth = .01f, fixedHeight = .01f };
        quietStyle.normal.textColor = Color.clear;
        quietStyle.normal.background = Clear();
        return quietStyle;
    }

    // Called from LateUpdate, i.e. before any OnGUI of the frame.
    private void QuietGarageHud(bool quiet)
    {
        if (quiet && walker != null && !walkerQuiet && HintField != null && ReticleField != null)
        {
            savedHint = HintField.GetValue(walker);
            savedReticle = ReticleField.GetValue(walker);
            HintField.SetValue(walker, QuietStyle());
            ReticleField.SetValue(walker, QuietStyle());
            walkerQuiet = true;
        }
        if (quiet) return;
        RestoreSkin();
        if (walkerQuiet)
        {
            if (walker != null)
            {
                HintField.SetValue(walker, savedHint);
                ReticleField.SetValue(walker, savedReticle);
            }
            savedHint = savedReticle = null;
            walkerQuiet = false;
        }
    }

    // The garage notices use the default skin box; it can only be reached
    // from OnGUI. The original style state is kept and restored exactly.
    private void QuietSkinFromGui()
    {
        if (skinQuiet) return;
        quietSkinBox = GUI.skin.box;
        var state = quietSkinBox.normal;
        savedBoxState = new GUIStyleState { background = state.background, textColor = state.textColor };
#if UNITY_EDITOR
        // Editor-only HiDPI variants of the box background.
        savedScaledBackgrounds = state.scaledBackgrounds;
        state.scaledBackgrounds = new[] { Clear() };
#endif
        state.background = Clear();
        state.textColor = Color.clear;
        skinQuiet = true;
    }

    private void RestoreSkin()
    {
        if (!skinQuiet) return;
        if (quietSkinBox != null && savedBoxState != null)
        {
            var state = quietSkinBox.normal;
            state.background = savedBoxState.background;
#if UNITY_EDITOR
            state.scaledBackgrounds = savedScaledBackgrounds;
#endif
            state.textColor = savedBoxState.textColor;
        }
        skinQuiet = false;
        quietSkinBox = null;
        savedBoxState = null;
    }

    private void OnDestroy() { QuietGarageHud(false); }
}
