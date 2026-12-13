using System;
using System.Collections.Generic;
using UnityEngine;

public static partial class OpenWorldLandscape
{
    private static List<Renderer> BuildRegionalStation(GameObject asset, Transform parent, float side, float pad,
        float shopFloor, Func<float, float, float> paved, List<Renderer> details)
    {
        var station = UnityEngine.Object.Instantiate(asset, parent, false);
        station.name = "Innerscene service station";
        var meshes = station.GetComponentsInChildren<MeshFilter>();
        float canopyZ = 0f, storeZ = 0f;
        foreach (var mesh in meshes)
        {
            string name = mesh.name;
            if (name == "Canopy") canopyZ = station.transform.InverseTransformPoint(mesh.GetComponent<Renderer>().bounds.center).z;
            if (name == "Store") storeZ = station.transform.InverseTransformPoint(mesh.GetComponent<Renderer>().bounds.center).z;
        }
        // Orient the storefront toward the public road after the importer has
        // converted the model from glTF's handedness.
        station.transform.localPosition = new Vector3(side * 38f, pad - .11f, 0);
        station.transform.localRotation = Quaternion.Euler(0, -side * Mathf.Sign(canopyZ - storeZ) * 90f, 0);

        var visible = new List<Renderer>(meshes.Length);
        foreach (var mesh in meshes)
        {
            string name = mesh.name;
            if (name == "Forecourt")
            {
                // The imported slab is flat. The site's collision surface
                // grades into the existing road and supports the canopy.
                mesh.gameObject.SetActive(false);
                continue;
            }
            if (name.StartsWith("Store", StringComparison.Ordinal) || name == "Vent pipes")
                mesh.transform.position += Vector3.up * (shopFloor - station.transform.localPosition.y);
            else if (name is "Price pylon" or "Air stand" or "Fill covers" or "Bins")
            {
                Bounds bounds = mesh.GetComponent<Renderer>().bounds;
                Vector3 local = parent.InverseTransformPoint(bounds.center);
                float y = paved(local.x * side, local.z);
                mesh.transform.position += Vector3.up * (y - bounds.min.y - (name == "Fill covers" ? .012f : 0f));
            }

            var renderer = mesh.GetComponent<Renderer>();
            if (renderer == null) continue;
            if (name == "Store glass" && NeonCity50Materials.Get("ShopGlass") is Material shopGlass)
            {
                Vector3 face = Vector3.left * side;
                Vector3 along = Vector3.Cross(face, Vector3.up);
                Vector3 centre = renderer.bounds.center + face * .009f;
                var glass = new NeonPilotBatch(station.transform, "Glazed shop interior", shopGlass);
                foreach (float sign in new[] { -1f, 1f })
                {
                    for (int bay = 0; bay < 4; bay++)
                    {
                        float a = sign * (2.568f + bay * 1.716f), b = a + sign * 1.716f;
                        Pane(Mathf.Min(a, b), Mathf.Max(a, b), .588f, 2.852f);
                    }
                    float left = sign * .096f, right = sign * 1.23f;
                    Pane(Mathf.Min(left, right), Mathf.Max(left, right), .29f, 2.65f);
                }
                var glazing = glass.Finish(false);
                if (glazing != null)
                {
                    mesh.gameObject.SetActive(false);
                    visible.Add(glazing);
                    continue;
                }

                void Pane(float a, float b, float bottom, float top)
                {
                    Vector3 lower = new Vector3(centre.x, shopFloor + bottom, centre.z);
                    Vector3 upper = lower + Vector3.up * (top - bottom);
                    glass.QuadUV01(lower + along * a, upper + along * a, upper + along * b, lower + along * b);
                }
            }
            if (name == "Canopy band")
                renderer.sharedMaterial = GetMaterial("Neon Energy canopy enamel", new Color(.026f, .32f, .28f));
            if (name == "Price pylon")
            {
                Bounds bounds = renderer.bounds;
                for (int face = -1; face <= 1; face += 2)
                {
                    Vector3 outward = Vector3.right * face;
                    Vector3 centre = bounds.center + outward * (bounds.extents.x - .083f);
                    for (int row = 0; row < 3; row++)
                    {
                        centre.y = bounds.min.y + 2.85f + row;
                        StationText(centre, outward, row == 0 ? "DIESEL" : row == 1 ? "E10" : "SUPER", .044f,
                            new Color(.05f, .10f, .095f));
                    }
                }
            }
            visible.Add(renderer);
            if (name is "Store" or "Store roof" or "Store canopy" or "Canopy" or "Canopy columns" or "Dispensers" or "Pump islands" or "Bollards" or "Price pylon")
                mesh.gameObject.AddComponent<MeshCollider>().sharedMesh = mesh.sharedMesh;
        }
        var controls = new NeonPilotBatch(station.transform, "Fuel dispenser control panels",
            NeonCity50Materials.Get("SignDark"));
        float forward = Mathf.Sign(canopyZ - storeZ);
        foreach (float island in new[] { -9f, 0f, 9f })
        foreach (float dispenser in new[] { 9.8f, 12.2f })
        for (int face = -1; face <= 1; face += 2)
        {
            Vector3 outward = station.transform.TransformDirection(Vector3.right * face);
            Vector3 centre = station.transform.TransformPoint(new Vector3(island + face * .325f, 2.14f, forward * dispenser));
            Vector3 width = Vector3.Cross(outward, Vector3.up) * .38f;
            Vector3 height = Vector3.up * .235f;
            controls.QuadUV01(centre - width - height, centre - width + height, centre + width + height, centre + width - height);
            StationText(centre + outward * .008f + Vector3.up * .057f, outward, "0.00 L", .039f,
                new Color(.49f, .88f, .78f));
        }
        var pumpPanels = controls.Finish(false);
        if (pumpPanels != null) details.Add(pumpPanels);
        return visible;

        void StationText(Vector3 position, Vector3 outward, string caption, float size, Color color)
        {
            var label = new GameObject(caption);
            label.transform.SetParent(station.transform, false);
            label.transform.SetPositionAndRotation(position, Quaternion.LookRotation(-outward));
            var text = label.AddComponent<TextMesh>();
            text.text = caption;
            text.fontSize = 48;
            text.characterSize = size;
            text.anchor = TextAnchor.MiddleCenter;
            text.color = color;
            var owner = parent.GetComponent<NeonPhase5A3HighwayOwner>() ?? parent.gameObject.AddComponent<NeonPhase5A3HighwayOwner>();
            label.AddComponent<NeonAutobahnDepthText>().Configure(text, owner);
            details.Add(label.GetComponent<Renderer>());
        }
    }
}
