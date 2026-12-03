namespace AISmokingDetection.Business.Exceptions
{
    public sealed class StorageKeyAlreadyExistsException : Exception
    {
        public StorageKeyAlreadyExistsException(
            string storageKey,
            Exception? innerException = null)
            : base(
                $"A file with storage key '{storageKey}' already exists.",
                innerException)
        {
        }
    }
}
