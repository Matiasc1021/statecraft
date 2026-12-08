using UnityEngine;

namespace Deterrence.Visuals
{
    /// <summary>
    /// Particle effects built from code: smoke plumes, cooling-tower steam, and the
    /// fire-and-smoke burst of a strike. One soft puff texture, tinted per effect.
    /// </summary>
    public static class Fx
    {
        /// <summary>A continuous rising plume (smoke, steam). Returns the system so callers can start/stop it.</summary>
        public static ParticleSystem Plume(Transform parent, Vector3 localPos, Color colour, float rate, float size, float rise, float life)
        {
            var go = new GameObject("Plume");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f);         // cone points up

            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop            = true;
            main.duration        = 5f;
            main.startLifetime   = new ParticleSystem.MinMaxCurve(life * 0.8f, life * 1.2f);
            main.startSpeed      = new ParticleSystem.MinMaxCurve(rise * 0.7f, rise * 1.2f);
            main.startSize       = new ParticleSystem.MinMaxCurve(size * 0.7f, size * 1.3f);
            main.startRotation   = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor      = colour;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles    = 160;
            main.scalingMode     = ParticleSystemScalingMode.Hierarchy;

            var em = ps.emission;
            em.rateOverTime = rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle     = 10f;
            shape.radius    = size * 0.25f;

            var vel = ps.velocityOverLifetime;
            vel.enabled = true;
            vel.space   = ParticleSystemSimulationSpace.World;
            vel.x = new ParticleSystem.MinMaxCurve(0.6f, 1.4f);                 // prevailing wind
            vel.y = new ParticleSystem.MinMaxCurve(0f, 0f);
            vel.z = new ParticleSystem.MinMaxCurve(0.2f, 0.6f);

            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.5f), new Keyframe(1f, 2.4f)));

            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(0.6f, 0.6f), new GradientAlphaKey(0f, 1f) });
            col.color = g;

            var rot = ps.rotationOverLifetime;
            rot.enabled = true;
            rot.z = new ParticleSystem.MinMaxCurve(-0.4f, 0.4f);

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Surfaces.Particles(Color.white, false);
            r.renderMode     = ParticleSystemRenderMode.Billboard;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.sortingFudge   = 1f;

            ps.Play();
            return ps;
        }

        /// <summary>A one-shot explosion: flash, fireball, then a column of dark smoke. Cleans itself up.</summary>
        public static void Explosion(Vector3 at, Transform parent, float scale = 1f)
        {
            var root = new GameObject("Explosion");
            if (parent != null) root.transform.SetParent(parent, true);
            root.transform.position = at;

            Burst(root.transform, new Color(1f, 0.62f, 0.25f), true, 26, 2.8f * scale, 7f * scale, 0.9f);
            Burst(root.transform, new Color(0.18f, 0.16f, 0.15f), false, 22, 4.5f * scale, 3.5f * scale, 4.5f);

            var lightGo = new GameObject("Flash");
            lightGo.transform.SetParent(root.transform, false);
            lightGo.transform.localPosition = Vector3.up * 3f;
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.6f, 0.3f);
            light.range = 30f * scale;
            light.intensity = 8f;
            root.AddComponent<FxFade>().Init(light, 5.5f);
        }

        static void Burst(Transform parent, Color c, bool additive, int count, float size, float speed, float life)
        {
            var go = new GameObject(additive ? "Fire" : "Smoke");
            go.transform.SetParent(parent, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.duration = 0.3f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.6f, life);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.6f, size * 1.4f);
            main.startColor = c;
            main.gravityModifier = additive ? -0.05f : -0.12f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            var em = ps.emission;
            em.rateOverTime = 0f;
            em.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = size * 0.4f;
            var sol = ps.sizeOverLifetime;
            sol.enabled = true;
            sol.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 0.6f), new Keyframe(1f, additive ? 1.3f : 2.6f)));
            var col = ps.colorOverLifetime;
            col.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(additive ? new Color(0.6f, 0.2f, 0.1f) : Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(additive ? 0f : 0.8f, 0.5f), new GradientAlphaKey(0f, 1f) });
            col.color = g;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Surfaces.Particles(Color.white, additive);
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ps.Play();
        }
    }


}
