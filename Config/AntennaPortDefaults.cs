namespace ImpinjMiddleware.Config
{
    public class AntennaPortDefaults
    {
        // Número de puerto físico de la antena.
        public int PortNumber { get; set; }
        // Indica si la antena inicia habilitada.
        public bool IsEnabled { get; set; }
        // Potencia inicial en dBm que se aplicará al arrancar.
        public double TxPowerInDbm { get; set; }
        // Sensibilidad inicial en dBm que se aplicará al arrancar.
        public int RxSensitivityInDbm { get; set; }
    }
}
