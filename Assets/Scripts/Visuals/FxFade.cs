using UnityEngine;

namespace Deterrence.Visuals
{
    /// <summary>Fades an effect's light and destroys the effect when it has finished.</summary>
    public class FxFade : MonoBehaviour
    {
        Light _light;
        float _life, _t;
        float _startIntensity;

        public void Init(Light light, float life)
        {
            _light = light;
            _life  = life;
            _startIntensity = light != null ? light.intensity : 0f;
        }

        void Update()
        {
            _t += Time.deltaTime;
            if (_light != null) _light.intensity = _startIntensity * Mathf.Clamp01(1f - _t / 0.6f);
            if (_t >= _life) Destroy(gameObject);
        }
    }
}
