using UnityEngine;

namespace HowToFish.ModMenu.Aim;

// one-pole low pass with a frame-rate independent coefficient. the source it filters
// (item.fakeworldvelocity) only changes at fixedupdate cadence, so a per-frame lerp would smooth
// by a different amount at 60 and 144 fps
public struct VelocitySmoother
{
    private Vector3 _value;
    private bool _primed;

    public Vector3 Value => _value;

    public void Reset()
    {
        _value = Vector3.zero;
        _primed = false;
    }

    /// <param name="rate">Inverse of the smoothing time constant, in inverse seconds.</param>
    public Vector3 Step(Vector3 sample, float deltaTime, float rate)
    {
        if (!_primed)
        {
            // adopt the first sample outright: ramping in from zero would report a stationary
            // target for the first few frames of every acquisition
            _primed = true;
            return _value = sample;
        }
        if (deltaTime <= 0f || rate <= 0f)
            return _value;
        return _value += (sample - _value) * (1f - Mathf.Exp(-rate * deltaTime));
    }
}
