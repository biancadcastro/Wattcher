using System.Threading.Tasks;
using Windows.Foundation;
using Windows.Storage.Streams;

namespace Wattcher
{
    /// <summary>
    /// Ponte mínima entre as APIs do Windows (WinRT) e o C# do .NET Framework, sem depender
    /// do Windows.winmd unificado do SDK (que não está instalado aqui).
    /// </summary>
    internal static class WinRt
    {
        public static Task<T> AsTask<T>(this IAsyncOperation<T> op)
        {
            var tcs = new TaskCompletionSource<T>();
            op.Completed = (o, status) =>
            {
                if (status == AsyncStatus.Completed) tcs.TrySetResult(o.GetResults());
                else if (status == AsyncStatus.Error) tcs.TrySetException(o.ErrorCode);
                else tcs.TrySetCanceled();
            };
            return tcs.Task;
        }

        public static byte[] Bytes(this IBuffer buffer)
        {
            var bytes = new byte[buffer.Length];
            using (var r = DataReader.FromBuffer(buffer)) r.ReadBytes(bytes);
            return bytes;
        }
    }
}
