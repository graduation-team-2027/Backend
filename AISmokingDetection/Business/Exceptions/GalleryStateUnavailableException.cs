namespace AISmokingDetection.Business.Exceptions
{
    public class GalleryStateUnavailableException : InvalidOperationException
    {
        public GalleryStateUnavailableException(string message)
            : base(message)
        {
        }
    }
}
