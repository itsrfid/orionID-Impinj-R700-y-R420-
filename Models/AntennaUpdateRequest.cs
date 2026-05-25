namespace ImpinjMiddleware.Models
{
    public class AntennaUpdateRequest
    {
        public bool? IsEnabled { get; set; }
        public double? TxPowerInDbm { get; set; }
        public int? RxSensitivityInDbm { get; set; }
    }
}
