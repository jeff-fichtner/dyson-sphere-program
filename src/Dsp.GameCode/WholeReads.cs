namespace Dsp.GameCode;

/// <summary>A save opened for the game's code, which counts on every read to bring all it asks for.</summary>
internal sealed class WholeReads(string path) : FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1 << 20)
{
    /// <summary>The span read of a derived stream comes through here too.</summary>
    public override int Read(byte[] buffer, int offset, int count)
    {
        var done = 0;
        while (done < count)
        {
            var read = base.Read(buffer, offset + done, count - done);
            if (read == 0)
            {
                break;
            }
            done += read;
        }
        return done;
    }
}
