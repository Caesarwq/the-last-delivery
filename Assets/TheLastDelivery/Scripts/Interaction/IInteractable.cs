namespace TheLastDelivery
{
    /// <summary>
    /// Oyuncunun bakıp E tuşuyla kullanabileceği her şey (kapı, telefon, eşya...) bu arayüzü uygular.
    /// </summary>
    public interface IInteractable
    {
        /// <summary>Ekranda gösterilecek kısa metin, örneğin "Open".</summary>
        string Prompt { get; }

        void Interact(Interactor interactor);
    }
}
