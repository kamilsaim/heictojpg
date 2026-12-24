using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;

[assembly: AssemblyVersion("1.0.0.0")]
[assembly: ComVisible(false)]

// Dosya Gezgini'nin HEIC kucuk resimleri icin yukledigi eklenti. Windows bunu Gezgin'in icinde
// degil ayri bir surecte (dllhost.exe) calistirir; bir hata Gezgin'i etkilemez.
namespace HeicDonustur
{
    [ComImport, Guid("b824b49d-22ac-4161-ac8a-9916e8fa3f7f"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown), ComVisible(true)]
    public interface IInitializeWithStream
    {
        void Initialize(IStream stream, uint mode);
    }

    [ComImport, Guid("e357fccd-a995-4576-b01f-234630154e96"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown), ComVisible(true)]
    public interface IThumbnailProvider
    {
        void GetThumbnail(uint size, out IntPtr bitmap, out int alphaType);
    }

    [ComVisible(true), Guid("7B0E6A52-3C1D-4F0B-9E57-5C2A6D1F8E34"), ClassInterface(ClassInterfaceType.None)]
    public sealed class KucukResim : IInitializeWithStream, IThumbnailProvider
    {
        private const long MaxBytes = 200L * 1024 * 1024;
        private byte[] _data;

        static KucukResim()
        {
            string dir = Path.GetDirectoryName(new Uri(Assembly.GetExecutingAssembly().CodeBase).LocalPath);
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object s, ResolveEventArgs e)
            {
                string name = new AssemblyName(e.Name).Name;
                if (name != "Magick.NET.Core" && name != "Magick.NET-Q8-x64") return null;
                return Assembly.LoadFrom(Path.Combine(dir, name + ".dll"));
            };
        }

        public void Initialize(IStream stream, uint mode)
        {
            System.Runtime.InteropServices.ComTypes.STATSTG st;
            stream.Stat(out st, 1); // STATFLAG_NONAME
            if (st.cbSize <= 0 || st.cbSize > MaxBytes) throw new COMException("Boyut", unchecked((int)0x80004005));

            byte[] data = new byte[st.cbSize];
            byte[] chunk = new byte[1 << 20];
            IntPtr readPtr = Marshal.AllocCoTaskMem(4);
            try
            {
                int total = 0;
                while (total < data.Length)
                {
                    stream.Read(chunk, Math.Min(chunk.Length, data.Length - total), readPtr);
                    int n = Marshal.ReadInt32(readPtr);
                    if (n <= 0) throw new EndOfStreamException();
                    Buffer.BlockCopy(chunk, 0, data, total, n);
                    total += n;
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(readPtr);
                Marshal.ReleaseComObject(stream);
            }
            _data = data;
        }

        public void GetThumbnail(uint size, out IntPtr bitmap, out int alphaType)
        {
            alphaType = 1; // WTSAT_RGB
            bitmap = Create((int)Math.Min(size, 2560u));
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private IntPtr Create(int size)
        {
            HeicPicture p = HeicReader.Read(_data, size, size);
            _data = null;
            using (p.Image) return p.Image.GetHbitmap();
        }
    }
}
