using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Shopping.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class PublicConversations : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "conversations",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    owner_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    state_json = table.Column<string>(type: "jsonb", nullable: true),
                    version = table.Column<int>(type: "integer", nullable: false),
                    message_count = table.Column<int>(type: "integer", nullable: false),
                    turn_lock_token = table.Column<Guid>(type: "uuid", nullable: true),
                    turn_locked_until = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    turn_client_message_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversations", x => x.id);
                    table.CheckConstraint("ck_conversations_lock_complete", "(turn_lock_token IS NULL) = (turn_locked_until IS NULL)");
                    table.CheckConstraint("ck_conversations_owner_not_blank", "btrim(owner_id) <> ''");
                    table.CheckConstraint("ck_conversations_state_object", "state_json IS NULL OR jsonb_typeof(state_json) = 'object'");
                });

            migrationBuilder.CreateTable(
                name: "conversation_messages",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    conversation_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sequence_number = table.Column<int>(type: "integer", nullable: false),
                    role = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    text = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: false),
                    client_message_id = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    response_json = table.Column<string>(type: "jsonb", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_conversation_messages", x => x.id);
                    table.CheckConstraint("ck_conversation_messages_response_object", "response_json IS NULL OR jsonb_typeof(response_json) = 'object'");
                    table.CheckConstraint("ck_conversation_messages_role", "role IN ('user', 'assistant')");
                    table.CheckConstraint("ck_conversation_messages_role_fields", "(role = 'user' AND client_message_id IS NOT NULL AND response_json IS NULL) OR (role = 'assistant' AND client_message_id IS NULL AND response_json IS NOT NULL)");
                    table.CheckConstraint("ck_conversation_messages_sequence_positive", "sequence_number >= 1");
                    table.ForeignKey(
                        name: "fk_conversation_messages_conversation_id",
                        column: x => x.conversation_id,
                        principalTable: "conversations",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ux_conversation_messages_conversation_id_client_message_id",
                table: "conversation_messages",
                columns: new[] { "conversation_id", "client_message_id" },
                unique: true,
                filter: "client_message_id IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "ux_conversation_messages_conversation_id_sequence_number",
                table: "conversation_messages",
                columns: new[] { "conversation_id", "sequence_number" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_conversations_owner_id_updated_at",
                table: "conversations",
                columns: new[] { "owner_id", "updated_at" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "conversation_messages");

            migrationBuilder.DropTable(
                name: "conversations");
        }
    }
}
