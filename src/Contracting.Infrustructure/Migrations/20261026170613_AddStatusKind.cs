using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Contracting.Infrustructure.Migrations
{
    /// <summary>
    /// Adds master.Statuses.Kind — the semantic meaning of a status (see StatusKinds), so that
    /// behaviour no longer depends on substring-matching the status name.
    ///
    /// The backfill below reproduces StatusKindResolver.ResolveKind exactly: same keyword lists,
    /// same priority order. Every existing row therefore gets the kind that the old name matching
    /// was already resolving it to, so this migration changes no behaviour on existing data.
    /// </summary>
    public partial class AddStatusKind : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "Kind",
                schema: "master",
                table: "Statuses",
                type: "nvarchar(30)",
                maxLength: 30,
                nullable: true);

            // Code, nameEn and nameAr are joined with '|' so one haystack can be searched. No
            // keyword contains '|', so this is equivalent to matching each field separately.
            // '[_]' escapes the underscore, which is a single-character wildcard in LIKE.
            // Order matches ResolveKind: narrower meanings win (e.g. "Pending Information" is
            // PendingInfo, not New — whose list contains "pending").
            migrationBuilder.Sql(@"
UPDATE s
SET Kind =
    CASE
        WHEN x.h LIKE N'%missing info%' OR x.h LIKE N'%missing[_]information%' THEN N'PendingInfo'
        WHEN x.h LIKE N'%hold%'                                               THEN N'OnHold'
        WHEN x.h LIKE N'%cancel%'                                             THEN N'Cancelled'
        WHEN x.h LIKE N'%reject%' OR x.h LIKE N'%denied%' OR x.h LIKE N'%deny%' THEN N'Rejected'
        WHEN x.h LIKE N'%complete%' OR x.h LIKE N'%done%'
          OR x.h LIKE N'%finish%'   OR x.h LIKE N'%closed%'                   THEN N'Completed'
        WHEN x.h LIKE N'%delay%' OR x.h LIKE N'%late%' OR x.h LIKE N'%overdue%' THEN N'Delayed'
        WHEN x.h LIKE N'%progress%' OR x.h LIKE N'%processing%'
          OR x.h LIKE N'%working%'                                            THEN N'InProgress'
        WHEN x.h LIKE N'%new%'       OR x.h LIKE N'%pending%'
          OR x.h LIKE N'%open%'      OR x.h LIKE N'%submitted%'
          OR x.h LIKE N'%created%'                                            THEN N'New'
        ELSE N'Custom'
    END
FROM master.Statuses s
CROSS APPLY (
    SELECT LOWER(CONCAT(COALESCE(s.Code, N''), N'|', COALESCE(s.nameEn, N''), N'|', COALESCE(s.nameAr, N''))) AS h
) x
WHERE s.Kind IS NULL;
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "Kind",
                schema: "master",
                table: "Statuses");
        }
    }
}
