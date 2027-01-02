using System.Text;
using System.Threading.Channels;
using Surl.McpServing;

namespace Surl.Mcp;

/// <summary>An in-memory real tool whose answers, crash and hang a test decides.</summary>
internal sealed class UnitTestRealToolProcess : IRealToolProcess
{
    public const int KilledExitCode = 137;

    private readonly UnitTestChannelInputStream output = new();

    private readonly UnitTestChannelInputStream error = new();

    private readonly UnitTestToolInput input;

    private readonly TaskCompletionSource<int> exit = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public UnitTestRealToolProcess() => input = new UnitTestToolInput(InputEnded);

    public Stream Input => input;

    public Stream Output => output;

    public Stream Error => error;

    public TaskCompletionSource InputEnded { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public bool Killed { get; private set; }

    public Task<string> NextInputAsync() => input.NextAsync();

    public void BreakInput() => input.Broken = true;

    public void Write(string line) => output.WriteLine(line);

    public void WriteError(string text) => error.WriteLine(text.TrimEnd('\n'));

    public void End(int exitCode)
    {
        exit.TrySetResult(exitCode);
        output.Complete();
        error.Complete();
    }

    public Task<int> WaitForExitAsync() => exit.Task;

    public void Kill()
    {
        if (!exit.Task.IsCompleted)
        {
            Killed = true;
            End(KilledExitCode);
        }
    }

    public void Dispose()
    {
    }

    // Standard input of the tool: every write is one line; broken, it fails as a closed pipe does.
    private sealed class UnitTestToolInput(TaskCompletionSource ended) : Stream
    {
        private readonly Channel<string> lines = Channel.CreateUnbounded<string>();

        public bool Broken { get; set; }

        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => true;

        public override long Length => throw new NotSupportedException();

        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public async Task<string> NextAsync() => await lines.Reader.ReadAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(30));

        public override ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken cancellationToken = default)
        {
            if (Broken)
            {
                throw new IOException("The pipe is closed.");
            }

            lines.Writer.TryWrite(Encoding.UTF8.GetString(buffer.Span));
            return ValueTask.CompletedTask;
        }

        public override Task FlushAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public override void Flush()
        {
        }

        public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            ended.TrySetResult();
            if (Broken)
            {
                throw new IOException("The pipe is closed.");
            }
        }
    }
}
