using Azrng.Core.Model;
using ClickHouse.Client.ADO;
using ClickHouse.Client.ADO.Parameters;
using ClickHouse.Client.Numerics;
using System;
using System.Data.Common;

namespace Azrng.DataAccess.Helper
{
    public class ClickHouseDbHelper : DbHelperBase
    {
        public ClickHouseDbHelper(string connectionString) : base(connectionString) { }

        public ClickHouseDbHelper(DataSourceConfig dataSourceConfig) : base(dataSourceConfig)
        {
            ConnectionString = DataSourceConnectionStringBuilder.Build(DatabaseType.ClickHouse, dataSourceConfig);
        }

        protected override DbConnection GetConnection()
        {
            return new ClickHouseConnection(ConnectionString);
        }

        public override Task<object[][]> QueryArrayAsync(string sql, object? parameters = null, bool header = true)
            => QueryArrayAsync(sql, parameters, header, null);

        private protected override object ReadArrayValue(DbDataReader reader, int index)
            => ConvertReaderValueObject(reader[index], reader.GetFieldType(index)) ?? DBNull.Value;

        public override DbParameter SetParameter(string key, object value)
        {
            return new ClickHouseDbParameter { ParameterName = key, Value = value };
        }

        /// <summary>
        /// 转换读取的对象
        /// </summary>
        /// <param name="readerValue"></param>
        /// <param name="readerValueType"></param>
        /// <returns></returns>
        public override object? ConvertReaderValueObject(object? readerValue, Type readerValueType)
        {
            if (readerValue == null)
                return null;

            if (readerValueType == typeof(DateTime))
            {
                if (DataSourceConfig.TimeIsUtc)
                {
                    var timeZone = TimeZoneInfo.FindSystemTimeZoneById(DataSourceConfig.TimeZoneId);
                    return TimeZoneInfo
                           .ConvertTimeFromUtc(Convert.ToDateTime(readerValue), timeZone)
                           .ToStandardString();
                }
                else
                {
                    return readerValue.ToString()!.ToDateTime().ToStandardString();
                }
            }
            else if (DataSourceConfig.DecimalIsTwo &&
                     (readerValueType == typeof(decimal) ||
                      readerValueType == typeof(double) ||
                      readerValueType == typeof(float) ||
                      readerValueType == typeof(ClickHouseDecimal)))
            {
                return Math.Round(Convert.ToDouble(readerValue), 2);
            }

            return readerValue;
        }
    }
}