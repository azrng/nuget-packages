namespace Azrng.EventBus.RabbitMQ;

/// <summary>
/// 单个连接的发布通道，同一时刻只允许一条消息等待确认。
/// </summary>
internal sealed class RabbitMQPublisher(IConnection connection, string exchange) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IModel? _channel;
    private bool _closed;

    public async Task PublishAsync(string key, Guid id, byte[] body, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_closed || !connection.IsOpen)
            {
                throw new IOException("RabbitMQ 连接已断开");
            }

            string? returned;
            try
            {
                if (_channel is not { IsOpen: true })
                {
                    ResetChannel();
                    _channel = connection.CreateModel();
                    _channel.ConfirmSelect();
                }

                returned = await SendAsync(_channel, key, id, body, cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                // 超时或取消后仍可能收到迟到的确认，不能让下一次发布复用此通道。
                ResetChannel();
                throw;
            }

            if (returned != null)
            {
                throw new InvalidOperationException($"RabbitMQ 消息 {id} 未路由到队列，交换机 {exchange}，路由键 {key}，{returned}");
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string?> SendAsync(IModel channel, string key, Guid id, byte[] body, CancellationToken token)
    {
        var confirmation = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        string? returned = null;

        // 同一通道的 mandatory 退信先于确认抵达，等到确认再释放通道给下一条消息。
        void OnReturn(object? sender, BasicReturnEventArgs args) => returned = $"{args.ReplyCode} {args.ReplyText}";
        void OnAck(object? sender, BasicAckEventArgs args) => confirmation.TrySetResult(returned);
        void OnNack(object? sender, BasicNackEventArgs args) =>
            confirmation.TrySetException(new IOException($"RabbitMQ 拒绝消息 {id}"));
        void OnShutdown(object? sender, ShutdownEventArgs args) =>
            confirmation.TrySetException(new AlreadyClosedException(args));

        channel.BasicReturn += OnReturn;
        channel.BasicAcks += OnAck;
        channel.BasicNacks += OnNack;
        channel.ModelShutdown += OnShutdown;
        try
        {
            token.ThrowIfCancellationRequested();
            var properties = channel.CreateBasicProperties();
            properties.Persistent = true;
            properties.MessageId = id.ToString();
            channel.BasicPublish(exchange, key, mandatory: true, properties, body);
            return await confirmation.Task.WaitAsync(TimeSpan.FromSeconds(10), token).ConfigureAwait(false);
        }
        finally
        {
            channel.BasicReturn -= OnReturn;
            channel.BasicAcks -= OnAck;
            channel.BasicNacks -= OnNack;
            channel.ModelShutdown -= OnShutdown;
        }
    }

    private void ResetChannel()
    {
        var old = _channel;
        _channel = null;
        old?.Dispose();
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _closed = true;
            ResetChannel();
        }
        finally
        {
            _gate.Release();
        }
    }
}
