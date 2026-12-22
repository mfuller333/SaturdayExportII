using System.Runtime.InteropServices;

static class Cuda
{
    private const string Library = "SaturdayVectors";

    [DllImport(Library, EntryPoint = "rank_cosines", CallingConvention = CallingConvention.Cdecl)]
    private static extern int Rank([In] float[] xy, int count, float qx, float qy, [Out] float[] scores);

    static Cuda()
    {
        // Load only the explicitly built sibling library, never search PATH for this module.
        NativeLibrary.SetDllImportResolver(typeof(Cuda).Assembly, (name, assembly, _) =>
        {
            if (name != Library) return IntPtr.Zero;
            string file = OperatingSystem.IsWindows() ? "SaturdayVectors.dll" : "libSaturdayVectors.so";
            return NativeLibrary.Load(Path.Combine(AppContext.BaseDirectory, file), assembly,
                DllImportSearchPath.System32 | DllImportSearchPath.UseDllDirectoryForDependencies);
        });
    }

    public static float[] Compare(float[] xy)
    {
        int count = xy.Length / 2;
        if (count is < 2 or > Ranking.MaxCount || xy.Length % 2 != 0)
            throw new ArgumentException("Invalid coordinate batch.");
        var scores = new float[count];
        int status = Rank(xy, count, 1, 0, scores);
        if (status != 0)
            throw new InvalidOperationException($"CUDA runtime returned error {status}. Check the GPU and driver.");
        return scores;
    }
}
