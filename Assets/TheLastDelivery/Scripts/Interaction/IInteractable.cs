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

namespace TheLastDelivery
{
    /// <summary>
    /// İkinci bir eylemi olan nesneler (R tuşu), örneğin kapıyı kilitlemek.
    /// </summary>
    public interface ISecondaryInteractable
    {
        /// <summary>Boşsa R ipucu gösterilmez (örn. kapı açıkken veya kilit öbür taraftayken).</summary>
        string SecondaryPrompt(Interactor interactor);

        void SecondaryInteract(Interactor interactor);
    }
}
