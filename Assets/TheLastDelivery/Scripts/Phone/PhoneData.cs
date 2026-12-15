using System;
using System.Collections.Generic;

namespace TheLastDelivery
{
    [Serializable]
    public class PhoneMessage
    {
        public string sender;
        public string text;
        public string time;
        public bool fromMe;
    }

    /// <summary>Bir kişiyle (veya numarayla) olan mesajlaşma.</summary>
    public class Conversation
    {
        public string contact;
        public readonly List<PhoneMessage> messages = new List<PhoneMessage>();
        public readonly List<string> quickReplies = new List<string>();
        public bool unread;
        public bool canBlock;
        public bool blocked;
        public float lastActivity;
        /// <summary>Ethan mesaj attı ve cevap bekliyor; cevap gelene kadar yeni mesaj atamaz.</summary>
        public bool awaitingReply;
        /// <summary>Karşı taraf şu an yazıyor ("..." göstergesi).</summary>
        public bool typing;

        public PhoneMessage LastMessage => messages.Count > 0 ? messages[messages.Count - 1] : null;
        public bool CanSend => !blocked && !awaitingReply && quickReplies.Count > 0;
    }

    [Serializable]
    public class FoodItem
    {
        public string name;
        public string price;

        public FoodItem() { }

        public FoodItem(string name, string price)
        {
            this.name = name;
            this.price = price;
        }
    }

    [Serializable]
    public class Restaurant
    {
        public string name;
        public List<FoodItem> items = new List<FoodItem>();
    }

    public enum OrderState
    {
        Preparing,
        OnTheWay,
        Arriving,
        Delivered
    }

    public class DeliveryOrder
    {
        public Restaurant restaurant;
        public FoodItem item;
        public OrderState state;
        public float secondsLeft;
        public float totalSeconds;
        public string driverName;

        public bool IsActive => state != OrderState.Delivered;
    }
}
