using Microsoft.Data.SqlClient;
using ImpinjMiddleware.Config;
using Serilog;

namespace ImpinjMiddleware.Database
{
    public static class DatabaseInitializer
    {
        public static void EnsureDatabaseAndTables()
        {
            try
            {
                var builder = new SqlConnectionStringBuilder(AppSettings.ConnectionString);
                string databaseName = builder.InitialCatalog;

                // Conectamos a master para revisar/crear la BD
                builder.InitialCatalog = "master";
                bool dbCreated = false;

                using (var connection = new SqlConnection(builder.ConnectionString))
                {
                    connection.Open();

                    // ¿La BD ya existe?
                    const string checkDbQuery = @"
                        IF EXISTS (SELECT name FROM sys.databases WHERE name = @dbName)
                            SELECT 1
                        ELSE
                            SELECT 0;";

                    using (var checkCmd = new SqlCommand(checkDbQuery, connection))
                    {
                        checkCmd.Parameters.AddWithValue("@dbName", databaseName);
                        int exists = (int)checkCmd.ExecuteScalar();

                        if (exists == 1)
                        {
                            Log.Information("La base de datos {Database} ya existe, no se crea de nuevo.", databaseName);
                        }
                        else
                        {
                            string createDbQuery = $"CREATE DATABASE [{databaseName}]";
                            using (var createCmd = new SqlCommand(createDbQuery, connection))
                            {
                                createCmd.ExecuteNonQuery();
                            }

                            dbCreated = true;
                            Log.Information("Base de datos {Database} creada correctamente.", databaseName);
                        }
                    }
                }

                // Ahora nos conectamos a la BD objetivo para crear/verificar la tabla
                using (var connection = new SqlConnection(AppSettings.ConnectionString))
                {
                    connection.Open();

                    string createTableQuery = @"
                        IF NOT EXISTS (SELECT * FROM sys.tables WHERE name = 'lector')
                        BEGIN
                            CREATE TABLE lector (
                                id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
                                RFID NVARCHAR(50) NOT NULL,
                                date DATETIME NULL,
                                antenna INT NULL,
                                ip_lector NVARCHAR(50) NULL
                            )
                        END";

                    using (var command = new SqlCommand(createTableQuery, connection))
                    {
                        command.ExecuteNonQuery();
                    }
                }

                if (dbCreated)
                {
                    Log.Information("Tabla Lector creada/verificada en la nueva base de datos {Database}.", databaseName);
                }
                else
                {
                    Log.Information("Tabla Lector verificada en la base de datos existente {Database}.", databaseName);
                }
            }
            catch (SqlException e)
            {
                Log.Error(e, "Error al crear/verificar la base de datos y tablas");
            }
        }
    }
}
