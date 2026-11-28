// SPDX-License-Identifier: GPL-3.0-only
using UnityEngine;

namespace DreamForge.World
{
    /// <summary>Turns a sprite quad (front facing -Z) about the vertical axis to face the camera that renders it.</summary>
    public sealed class Billboard : MonoBehaviour
    {
        void OnWillRenderObject()
        {
            var cam = Camera.current;
            if (cam == null) return;
            Vector3 f = cam.transform.forward;
            f.y = 0;
            if (f.sqrMagnitude < 1e-6f) return;
            transform.rotation = Quaternion.LookRotation(f, Vector3.up);
        }
    }
}
