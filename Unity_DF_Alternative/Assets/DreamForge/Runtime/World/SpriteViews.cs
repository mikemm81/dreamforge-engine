// SPDX-License-Identifier: GPL-3.0-only
using UnityEngine;

namespace DreamForge.World
{
    /// <summary>
    /// A sprite with several views (docs/formats/types.md: shape = base + frame x views + view). Like
    /// <see cref="Billboard"/> it turns to face the camera, and it shows the view for the angle between the
    /// thing's heading and the direction to the camera.
    ///
    /// INFERRED from data, not in docs:
    /// - Views are evenly spaced around the circle, and the view number rises clockwise seen from above.
    ///   View 0 is the front. A Gnoll's six views show it facing the viewer, facing the viewer's left, a
    ///   three-quarter back view facing left, its back, then the same on the right.
    /// - A spawn's facing (0-7) is a heading of facing x 45 degrees clockwise from y+1 (the same as the
    ///   player's yaw). NPCs standing against a wall face away from it: wall at x-1, facing 2; at x+1,
    ///   facing 6; at y-1, facing 0 (11 of the 14 NPCs that stand against exactly one wall).
    /// </summary>
    public sealed class SpriteViews : MonoBehaviour, ICameraFacing
    {
        Material[] materials;
        Vector3[] scales;
        float heading;
        MeshRenderer meshRenderer;

        public int CurrentView { get; private set; } = -1;
        public int ViewCount => materials?.Length ?? 0;
        /// <summary>One material per view (null where the view is an empty stub).</summary>
        public System.Collections.Generic.IReadOnlyList<Material> Views => materials;
        public float Heading => heading;

        /// <param name="views">One material per view; null where the view is an empty stub.</param>
        /// <param name="headingDegrees">Yaw the thing faces: 0 = y+1, 90 = x+1.</param>
        public void Init(Material[] views, Vector3[] viewScales, float headingDegrees)
        {
            materials = views;
            scales = viewScales;
            heading = headingDegrees;
            meshRenderer = GetComponent<MeshRenderer>();
        }

        /// <summary>The view shown to a camera at <paramref name="cameraPos"/> (world space).</summary>
        public int ViewFor(Vector3 cameraPos)
        {
            int n = materials.Length;
            Vector3 d = cameraPos - transform.position;
            float toCamera = Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg;
            float a = Mathf.Repeat(heading - toCamera, 360f);
            int v = Mathf.RoundToInt(a / (360f / n)) % n;
            if (materials[v] != null) return v;
            // An empty view: the nearest drawn one, the neighbour towards the back first. Documented for
            // monsters whose views 2 and 4 are empty (13 six-view NPC types in M): the back view, 3, is used.
            int back = n / 2;
            for (int k = 1; k <= n / 2; k++)
            {
                int a1 = (v + k) % n, a2 = (v - k + n) % n;
                int d1 = Mathf.Min(Mathf.Abs(a1 - back), n - Mathf.Abs(a1 - back));
                int d2 = Mathf.Min(Mathf.Abs(a2 - back), n - Mathf.Abs(a2 - back));
                int first = d1 <= d2 ? a1 : a2, second = first == a1 ? a2 : a1;
                if (materials[first] != null) return first;
                if (materials[second] != null) return second;
            }
            return v;
        }

        public void Show(int view)
        {
            if (view == CurrentView || materials[view] == null) return;
            CurrentView = view;
            meshRenderer.sharedMaterial = materials[view];
            transform.localScale = scales[view];
        }

        void OnEnable() => SpriteFacing.Add(this);
        void OnDisable() => SpriteFacing.Remove(this);

        /// <summary>Billboards the card to <paramref name="cam"/> and shows the view for the camera's angle.</summary>
        public void FaceCamera(Camera cam)
        {
            if (this == null || materials == null) return;
            if (SpriteFacing.Facing(cam, out var r)) transform.rotation = r;
            Show(ViewFor(cam.transform.position));
        }
    }
}
