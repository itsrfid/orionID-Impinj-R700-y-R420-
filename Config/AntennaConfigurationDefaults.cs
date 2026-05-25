namespace ImpinjMiddleware.Config
{
    public class AntennaConfigurationDefaults
    {
        // Lista de configuraciones específicas por lector.
        public List<ReaderAntennaDefaults> Readers { get; set; } = new();
        // Configuración base para cualquier lector sin override por IP.
        public List<AntennaPortDefaults> Global { get; set; } = new();
    }
}
