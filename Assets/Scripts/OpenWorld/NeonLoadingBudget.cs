using System;
using UnityEngine;

internal static class NeonLoadingBudget
{
    static bool active;
    static int uploadTimeSlice;
    static int uploadBufferSize;
    static UnityEngine.ThreadPriority loadingPriority;

    internal static void Begin()
    {
        if (active) return;
        uploadTimeSlice = QualitySettings.asyncUploadTimeSlice;
        uploadBufferSize = QualitySettings.asyncUploadBufferSize;
        loadingPriority = Application.backgroundLoadingPriority;
        active = true;
        QualitySettings.asyncUploadTimeSlice = Math.Max(uploadTimeSlice, 16);
        QualitySettings.asyncUploadBufferSize = Math.Max(uploadBufferSize, 64);
        Application.backgroundLoadingPriority = UnityEngine.ThreadPriority.High;
    }

    internal static void End()
    {
        if (!active) return;
        QualitySettings.asyncUploadTimeSlice = uploadTimeSlice;
        QualitySettings.asyncUploadBufferSize = uploadBufferSize;
        Application.backgroundLoadingPriority = loadingPriority;
        active = false;
    }

    internal static void SetWarmupTarget(Camera camera, RenderTexture target)
    {
        camera.targetTexture = target;
        camera.aspect = (float)target.width / target.height;
    }
}
