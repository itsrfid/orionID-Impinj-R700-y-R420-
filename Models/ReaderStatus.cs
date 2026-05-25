namespace ImpinjMiddleware.Models
{
    public class ReaderStatus
    {
        public string Ip { get; set; }
        public bool IsConnected { get; set; }
        public DateTime? LastRead { get; set; }

    }
}
