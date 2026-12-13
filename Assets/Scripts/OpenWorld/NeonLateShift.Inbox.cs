using System.Collections.Generic;
using UnityEngine;

internal static partial class NeonLateShift
{
    private readonly struct Transmission
    {
        internal readonly Message Message;
        internal readonly string ClipId;
        internal Transmission(Message message, string clipId)
        { Message = message; ClipId = clipId; }
    }

    private static readonly Queue<Transmission> StoryTransmissions = new Queue<Transmission>();
    private static readonly Queue<Transmission> CrewTransmissions = new Queue<Transmission>();
    private static Transmission? transmission;
    private static float transmissionLeft;

    internal static Message CurrentTransmission => transmission?.Message;
    internal static Message CurrentAlert => transmission?.Message.reactionId == null ? CurrentTransmission : null;
    internal static bool HasTransmissions => transmission.HasValue || StoryTransmissions.Count > 0 || CrewTransmissions.Count > 0;
    internal static int UnreadCount
    {
        get
        {
            int count = 0;
            var messages = Saved?.messages;
            if (messages != null) foreach (var message in messages) if (message.unread) count++;
            return count;
        }
    }

    internal static bool MarkRead(State state)
    {
        if (state == null) return false;
        bool changed = false;
        foreach (var message in state.messages)
        {
            changed |= message.unread;
            message.unread = false;
        }
        return changed;
    }

    internal static State WithoutInbox(State state) => state == null ? new State() : new State
    {
        introduced = state.introduced,
        finalEpilogueCompleted = state.finalEpilogueCompleted,
        hanaKeysReceived = state.hanaKeysReceived,
        rank = state.rank,
        tracked = state.tracked,
        invited = state.invited,
        defeated = state.defeated,
        thursday = state.thursday
    };

    private static void AddMessage(State state, Message message)
    {
        if (state.messages.Count >= 512) state.messages.RemoveAt(0);
        state.messages.Add(message);
    }

    internal static Message AddOneTimeMessage(State state, string id, string speaker, string text)
    {
        state.reactionIds ??= new List<string>();
        if (state.reactionIds.Count >= 512 || state.reactionIds.Contains(id)) return null;
        var message = new Message { reactionId = id, speaker = speaker, text = text, unread = true };
        state.reactionIds.Add(id);
        AddMessage(state, message);
        return message;
    }

    internal static List<Message> AddReactions(State state, string trigger, string subject, int heat)
    {
        var book = NeonCrewReactionData.Current;
        if (book == null) return null;
        List<Message> added = null;
        foreach (var reaction in book.reactions)
        {
            if (reaction.trigger != trigger || (reaction.subject ?? "") != (subject ?? "") ||
                heat < reaction.minimumHeat) continue;
            var message = AddOneTimeMessage(state, reaction.id, reaction.speaker, reaction.text);
            if (message != null) (added ??= new List<Message>()).Add(message);
        }
        return added;
    }

    internal static void QueueReactions(List<Message> messages)
    {
        if (messages == null) return;
        foreach (var message in messages) CrewTransmissions.Enqueue(new Transmission(message, message.reactionId));
    }

    internal static void TickTransmissions(bool canShow)
    {
        NeonWorldAmbience.SuspendRadioVoice(!canShow);
        if (!canShow || NeonSaveSystem.LocalGarage == null) return;
        transmissionLeft -= Time.unscaledDeltaTime;
        if (transmission.HasValue && transmissionLeft > 0) return;
        transmission = null;
        if (StoryTransmissions.Count > 0) transmission = StoryTransmissions.Dequeue();
        else if (CrewTransmissions.Count > 0) transmission = CrewTransmissions.Dequeue();
        if (!transmission.HasValue) return;
        var item = transmission.Value;
        float seconds = NeonWorldAmbience.PlayRadioVoice(item.ClipId);
        float reading = item.Message.reactionId == null ? 8f : Mathf.Clamp(item.Message.text.Length / 22f, 4f, 7f);
        transmissionLeft = Mathf.Max(reading, seconds + .25f);
    }

    internal static void ClearTransmissions()
    {
        StoryTransmissions.Clear();
        CrewTransmissions.Clear();
        transmission = null;
        transmissionLeft = 0f;
        NeonWorldAmbience.StopRadioVoice();
    }

    internal static string RivalClip(string id, string phase) => $"late_shift_{id}_{phase}";
}
