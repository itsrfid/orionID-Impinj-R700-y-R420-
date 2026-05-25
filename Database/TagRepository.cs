using System;
using System.Collections.Generic;
using System.Text;
using Microsoft.Data.SqlClient;
using ImpinjMiddleware.Config;
using ImpinjMiddleware.Models;
using Serilog;

namespace ImpinjMiddleware.Database
{
    public static class TagRepository
    {
        public static void InsertTag(TagRead tag)
        {
            try
            {
                using var connection = new SqlConnection(AppSettings.ConnectionString);
                connection.Open();

                const string query = @"
                    IF NOT EXISTS (
                        SELECT 1 FROM lector 
                        WHERE RFID = @tag AND ip_lector = @reader
                    )
                    BEGIN
                        INSERT INTO lector (RFID, date, antenna, ip_lector)
                        VALUES (@tag, @date, @antenna, @reader);
                    END";

                using var command = new SqlCommand(query, connection);
                command.Parameters.AddWithValue("@tag", tag.Tag);
                command.Parameters.AddWithValue("@date", tag.ReadTime);
                command.Parameters.AddWithValue("@antenna", tag.Antenna);
                command.Parameters.AddWithValue("@reader", tag.ReaderIp);

                command.ExecuteNonQuery();

                Log.Debug("Tag {Tag} insertado desde el lector {Ip}", tag.Tag, tag.ReaderIp);
            }
            catch (SqlException e)
            {
                Log.Error(e, "Error al insertar tag {Tag} desde lector {Ip}", tag.Tag, tag.ReaderIp);
            }
        }

        /// <summary>
        /// Obtiene lecturas de tags con filtros opcionales.
        /// </summary>
        public static IEnumerable<TagRead> GetTags(
            string? readerIp = null,
            DateTime? from = null,
            DateTime? to = null,
            string? tag = null,
            int limit = 100)
        {
            var result = new List<TagRead>();

            try
            {
                using var connection = new SqlConnection(AppSettings.ConnectionString);
                connection.Open();

                var sql = new StringBuilder();
                sql.Append("SELECT TOP (@limit) RFID, date, antenna, ip_lector ");
                sql.Append("FROM lector WHERE 1 = 1 ");

                using var command = new SqlCommand();
                command.Connection = connection;
                command.Parameters.AddWithValue("@limit", limit);

                if (!string.IsNullOrWhiteSpace(readerIp))
                {
                    sql.Append("AND ip_lector = @readerIp ");
                    command.Parameters.AddWithValue("@readerIp", readerIp);
                }

                if (from.HasValue)
                {
                    sql.Append("AND date >= @from ");
                    command.Parameters.AddWithValue("@from", from.Value);
                }

                if (to.HasValue)
                {
                    sql.Append("AND date <= @to ");
                    command.Parameters.AddWithValue("@to", to.Value);
                }

                if (!string.IsNullOrWhiteSpace(tag))
                {
                    sql.Append("AND RFID = @tag ");
                    command.Parameters.AddWithValue("@tag", tag);
                }

                sql.Append("ORDER BY date DESC;");
                command.CommandText = sql.ToString();

                using var reader = command.ExecuteReader();
                while (reader.Read())
                {
                    result.Add(new TagRead
                    {
                        Tag = reader.GetString(0),
                        ReadTime = reader.GetDateTime(1),
                        Antenna = reader.GetInt32(2),
                        ReaderIp = reader.GetString(3)
                    });
                }
            }
            catch (SqlException e)
            {
                Log.Error(e, "Error al consultar lecturas de tags");
            }

            return result;
        }
    }
}
