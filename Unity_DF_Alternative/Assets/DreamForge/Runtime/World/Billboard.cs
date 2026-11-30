// SPDX-License-Identifier: GPL-3.0-only
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace DreamForge.World
{
    /// <summary>A sprite card that turns to face each camera before that camera renders.</summary>
    public interface ICameraFacing
    {
        void FaceCamera(Camera cam);
    }

    /// <summary>
    /// Turns every registered sprite card to face each camera just before it renders. Hooked to
    /// <see cref="RenderPipelineManager.beginCameraRendering"/> (URP and other scriptable pipelines) and
    /// <see cref="Camera.onPreCull"/> (the built-in pipeline). OnWillRenderObject is not used: under URP it gets
    /// no Camera.current in normal frames, so the cards never turned and went edge-on from the side.
    /// </summary>
    public static class SpriteFacing
    {
        static readonly List<ICameraFacing> cards = new List<ICameraFacing>();
        static bool hooked;

        public static void Add(ICameraFacing card)
        {
            cards.Add(card);
            if (hooked) return;
            RenderPipelineManager.beginCameraRendering += OnBeginCamera;
            Camera.onPreCull += Face;
            hooked = true;
        }

        public static void Remove(ICameraFacing card)
        {
            cards.Remove(card);
            if (cards.Count > 0 || !hooked) return;
            RenderPipelineManager.beginCameraRendering -= OnBeginCamera;
            Camera.onPreCull -= Face;
            hooked = false;
        }

        static void OnBeginCamera(ScriptableRenderContext context, Camera cam) => Face(cam);

        /// <summary>Faces every card to <paramref name="cam"/> (also for tests that render by hand).</summary>
        public static void Face(Camera cam)
        {
            if (cam == null) return;
            for (int i = 0; i < cards.Count; i++) cards[i].FaceCamera(cam);
        }

        /// <summary>The rotation that turns a card (front facing -Z) about the vertical axis to face <paramref name="cam"/>.</summary>
        public static bool Facing(Camera cam, out Quaternion rotation)
        {
            Vector3 f = cam.transform.forward;
            f.y = 0;
            rotation = f.sqrMagnitude > 1e-6f ? Quaternion.LookRotation(f, Vector3.up) : Quaternion.identity;
            return f.sqrMagnitude > 1e-6f;
        }
    }

    /// <summary>Turns a sprite quad (front facing -Z) about the vertical axis to face the camera that renders it.</summary>
    public sealed class Billboard : MonoBehaviour, ICameraFacing
    {
        void OnEnable() => SpriteFacing.Add(this);
        void OnDisable() => SpriteFacing.Remove(this);

        public void FaceCamera(Camera cam)
        {
            if (this != null && SpriteFacing.Facing(cam, out var r)) transform.rotation = r;
        }
    }
}
