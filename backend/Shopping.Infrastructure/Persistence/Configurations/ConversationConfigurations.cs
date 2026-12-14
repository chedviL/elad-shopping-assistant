using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Shopping.Domain.Conversations;
using Shopping.Infrastructure.Identity;

namespace Shopping.Infrastructure.Persistence.Configurations;

internal sealed class ConversationConfiguration : IEntityTypeConfiguration<Conversation>
{
    public void Configure(EntityTypeBuilder<Conversation> b)
    {
        b.ToTable("conversations", t =>
        {
            // Exactly one owner: a user (every new conversation) or, on legacy Phase 5 rows only, the anonymous owner.
            t.HasCheckConstraint("ck_conversations_one_owner", "(user_id IS NULL) <> (owner_id IS NULL)");
            t.HasCheckConstraint("ck_conversations_owner_not_blank", "owner_id IS NULL OR btrim(owner_id) <> ''");
            t.HasCheckConstraint("ck_conversations_state_object", "state_json IS NULL OR jsonb_typeof(state_json) = 'object'");
            t.HasCheckConstraint("ck_conversations_lock_complete", "(turn_lock_token IS NULL) = (turn_locked_until IS NULL)");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.LegacyOwnerId).HasColumnName("owner_id").HasMaxLength(Conversation.OwnerMaxLength);
        b.Property(x => x.Title).HasMaxLength(Conversation.TitleMaxLength);
        // Deleting a user deletes their conversations (and, by cascade, the messages).
        b.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.StateJson).HasColumnType("jsonb");
        b.Property(x => x.Version).IsConcurrencyToken();
        b.Property(x => x.TurnClientMessageId).HasMaxLength(ConversationMessage.ClientMessageIdMaxLength);
        // Every read is "this user's conversation" (isolation) and the history is listed by recency (keyset on updated_at, id).
        b.HasIndex(x => new { x.UserId, x.UpdatedAt, x.Id }).IsDescending(false, true, true);
    }
}

internal sealed class ConversationMessageConfiguration : IEntityTypeConfiguration<ConversationMessage>
{
    public void Configure(EntityTypeBuilder<ConversationMessage> b)
    {
        b.ToTable("conversation_messages", t =>
        {
            t.HasCheckConstraint("ck_conversation_messages_role", "role IN ('user', 'assistant')");
            t.HasCheckConstraint("ck_conversation_messages_sequence_positive", "sequence_number >= 1");
            // A user message always has its idempotency id; an assistant message always has its public snapshot.
            t.HasCheckConstraint("ck_conversation_messages_role_fields",
                "(role = 'user' AND client_message_id IS NOT NULL AND response_json IS NULL) "
                + "OR (role = 'assistant' AND client_message_id IS NULL AND response_json IS NOT NULL)");
            t.HasCheckConstraint("ck_conversation_messages_response_object", "response_json IS NULL OR jsonb_typeof(response_json) = 'object'");
        });
        b.HasKey(x => x.Id);
        b.Property(x => x.Id).ValueGeneratedNever();
        b.Property(x => x.Role).HasMaxLength(20).IsRequired();
        b.Property(x => x.Text).HasMaxLength(ConversationMessage.TextMaxLength).IsRequired();
        b.Property(x => x.ClientMessageId).HasMaxLength(ConversationMessage.ClientMessageIdMaxLength);
        b.Property(x => x.ResponseJson).HasColumnType("jsonb");
        b.HasOne<Conversation>().WithMany().HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
        b.HasIndex(x => new { x.ConversationId, x.SequenceNumber }).IsUnique();
        // A retried send (same client id) can never create a second turn.
        b.HasIndex(x => new { x.ConversationId, x.ClientMessageId }).IsUnique().HasFilter("client_message_id IS NOT NULL");
    }
}
