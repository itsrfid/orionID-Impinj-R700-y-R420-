namespace ImpinjMiddleware.Config
{
    public class ReaderAntennaDefaults
    {
        // IP del lector al que se le aplicará esta configuración.
        public string? Ip { get; set; }
        // Configuración de antenas para este lector.
        public List<AntennaPortDefaults> Antennas { get; set; } = new();
    }
}
