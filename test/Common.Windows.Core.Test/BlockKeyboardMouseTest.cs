namespace Common.Windows.Core.Test;

public class BlockKeyboardMouseTest
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(false, true)]
    public void SetInputBlocked_ReturnsNativeResult(bool block, bool nativeResult)
    {
        bool? requested = null;

        var result = BlockKeyboardMouseHelper.SetInputBlocked(block, true, value =>
        {
            requested = value;
            return nativeResult;
        });

        Assert.Equal(block, requested);
        Assert.Equal(nativeResult, result);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void SetInputBlocked_WithoutPermission_DoesNotCallWindows(bool block)
    {
        Assert.False(BlockKeyboardMouseHelper.SetInputBlocked(block, false, _ => throw new InvalidOperationException()));
    }
}
