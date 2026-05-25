namespace ImpinjMiddleware.Models
{
    public class AntennaState
    {
        public int PortNumber { get; set; }
        public bool IsEnabled { get; set; }
        public double TxPowerInDbm { get; set; }
        public int RxSensitivityInDbm { get; set; }
    }
}
