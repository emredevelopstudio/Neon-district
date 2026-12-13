using System;
using System.Collections.Generic;
using UnityEngine;

internal static class NeonCustomerDeliveryData
{
    internal const string Resource = "StoryData/customer_deliveries";
    internal const string Dealer = "westbogen";
    internal const string QaSessionKey = "NeonDistrict.CustomerDeliveries.Preview";

    [Serializable] internal sealed class Labels
    {
        public string title, intro, loan, goal, handoff, fee, bonusRules, confirm, back, cancel, blocked, unavailable,
            restoreFailed, saveFailed, travelBlocked, paid, cancelled;
    }

    [Serializable] internal sealed class Job
    {
        public string id, model, destination, description;
        public Vector3 target;
        public float radius;
        public int fee, bonus;

        internal bool AtTarget(Vector3 position, float speed)
        {
            var delta = position - target;
            return speed < 4f && Mathf.Abs(delta.y) < 2.5f &&
                delta.x * delta.x + delta.z * delta.z <= radius * radius;
        }

        internal int BaseReward(int integrity) => fee + (integrity >= 95 ? bonus : integrity >= 50 ? bonus / 2 : 0);
    }

    [Serializable] internal sealed class Book
    {
        public int version;
        public string dealer;
        public Vector3 departure;
        public float heading;
        public Labels ui;
        public Job[] jobs;
        internal Pose Departure => new Pose(departure, Quaternion.Euler(0f, heading, 0f));
    }

    private static Book book;
    private static bool loaded;
    internal static Book Current
    {
        get
        {
            if (loaded) return book;
            loaded = true;
            var asset = Resources.Load<TextAsset>(Resource);
            if (asset != null && TryLoad(asset.text, out book)) return book;
            Debug.LogWarning("Invalid or missing customer delivery catalogue at Resources/" + Resource);
            return null;
        }
    }

    internal static bool TryLoad(string json, out Book data)
    {
        data = null;
        if (string.IsNullOrWhiteSpace(json)) return false;
        Book candidate;
        try { candidate = JsonUtility.FromJson<Book>(json); }
        catch (ArgumentException) { return false; }
        if (candidate?.version != 1 || candidate.dealer != Dealer || candidate.ui == null ||
            !ValidPosition(candidate.departure) || !float.IsFinite(candidate.heading) || Mathf.Abs(candidate.heading) > 360f ||
            !NeonPrologueData.OnDeliveryApron(candidate.departure) || candidate.jobs == null ||
            candidate.jobs.Length < 5 || candidate.jobs.Length > 20) return false;
        var ui = candidate.ui;
        foreach (string label in new[] { ui.title, ui.intro, ui.bonusRules, ui.confirm, ui.back, ui.cancel, ui.blocked,
            ui.unavailable, ui.restoreFailed, ui.saveFailed, ui.travelBlocked, ui.cancelled })
            if (!NeonLateShiftData.Text(label, 200)) return false;
        if (!ValidFormat(ui.loan, "model") || !ValidFormat(ui.goal, "destination", 100) ||
            !ValidFormat(ui.handoff, "destination", "E", 100) || !ValidFormat(ui.fee, 1000, 100) ||
            !ValidFormat(ui.paid, 1000)) return false;
        var ids = new HashSet<string>();
        var models = new HashSet<string>();
        var positions = new HashSet<Vector3>();
        foreach (var job in candidate.jobs)
            if (job == null || !NeonLateShiftData.Key(job.id) || !ids.Add(job.id) ||
                !NeonVehicleCalibration.TryForVehicle(job.model, out _) || !models.Add(job.model) ||
                !NeonLateShiftData.Text(job.destination, 80) || !NeonLateShiftData.Text(job.description, 220) ||
                !ValidPosition(job.target) || !positions.Add(job.target) || Vector3.Distance(job.target, candidate.departure) < 200f ||
                !float.IsFinite(job.radius) || job.radius is < 3f or > 15f ||
                job.fee is < 1 or > 100000 || job.bonus is < 1 || job.bonus > job.fee) return false;
        data = candidate;
        return true;
    }

    private static bool ValidPosition(Vector3 p) => float.IsFinite(p.x) && float.IsFinite(p.y) && float.IsFinite(p.z) &&
        p.y is >= -20f and <= 100f && NeonWorldBounds.Playable(p);

    private static bool ValidFormat(string pattern, params object[] args)
    {
        if (!NeonLateShiftData.Text(pattern, 200)) return false;
        try { return string.Format(pattern, args).Length > 0; }
        catch (FormatException) { return false; }
    }
}
