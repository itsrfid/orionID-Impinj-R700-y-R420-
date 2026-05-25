namespace ImpinjMiddleware.Models
{
    public class TagRead
    {
        public string Tag { get; set; }
        public DateTime ReadTime { get; set; }
        public int Antenna { get; set; }
        public string ReaderIp { get; set; }
    }
}
