using System;

namespace Common.Cache.Redis
{
    /// <summary>异常扩展</summary>
    internal static class ExceptionExtension
    {
        /// <summary>只记录异常类型，避免异常消息和内部异常泄露凭据或业务数据。</summary>
        internal static string GetErrorType(this Exception ex)
        {
            return ex.GetBaseException().GetType().Name;
        }
    }
}
