#include <cuda_runtime.h>
#include "Cosine.h"

#if defined(_WIN32)
#define PUBLIC_API extern "C" __declspec(dllexport)
#else
#define PUBLIC_API extern "C" __attribute__((visibility("default")))
#endif

__global__ void compare_vectors(const float* xy, int count, float qx, float qy, float* scores)
{
    const int i = blockIdx.x * blockDim.x + threadIdx.x;
    if (i < count)
        scores[i] = cosine(qx, qy, xy[2 * i], xy[2 * i + 1]);
}

// Synchronous contract. Success means all scores are in the caller's host buffer.
PUBLIC_API int rank_cosines(const float* xy, int count, float qx, float qy, float* scores)
{
    if (!xy || !scores || count < 2 || count > 1000000)
        return static_cast<int>(cudaErrorInvalidValue);

    const size_t bytes = static_cast<size_t>(count) * sizeof(float);
    float* device = nullptr;
    cudaError_t status = cudaMalloc(reinterpret_cast<void**>(&device), 3 * bytes);
    if (status != cudaSuccess)
        return static_cast<int>(status);

    float* output = device + 2 * count;
    status = cudaMemcpy(device, xy, 2 * bytes, cudaMemcpyHostToDevice);
    if (status == cudaSuccess)
    {
        constexpr int threads = 256;
        compare_vectors<<<(count + threads - 1) / threads, threads>>>(device, count, qx, qy, output);
        status = cudaGetLastError();
    }
    if (status == cudaSuccess)
        status = cudaDeviceSynchronize();
    if (status == cudaSuccess)
        status = cudaMemcpy(scores, output, bytes, cudaMemcpyDeviceToHost);

    const cudaError_t cleanup = cudaFree(device);
    return static_cast<int>(status == cudaSuccess ? cleanup : status);
}
