#pragma once
#include <cmath>

// The same arithmetic can be checked with a host compiler without CUDA.
#if defined(__CUDACC__)
__host__ __device__
#endif
inline float cosine(float qx, float qy, float x, float y)
{
    const float denominator = sqrtf(qx * qx + qy * qy) * sqrtf(x * x + y * y);
    return denominator > 0.0f ? (qx * x + qy * y) / denominator : NAN;
}
