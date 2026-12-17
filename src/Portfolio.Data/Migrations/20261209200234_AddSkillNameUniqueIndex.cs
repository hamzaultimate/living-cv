using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Portfolio.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSkillNameUniqueIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Existing duplicates are NOT removed or renamed here: which of two rows to keep (they may sit in different groups) is the owner's call, and a
            // delete cannot be undone. If any skill name occurs more than once (ignoring case and surrounding spaces) the migration stops with a message that
            // names them, before anything is changed, and the transaction leaves the database as it was. The site still starts (Program logs the failed
            // migration); remove or rename the extra skills (admin: Skills list), then restart so this migration is applied.
            migrationBuilder.Sql("""
                IF EXISTS (SELECT 1 FROM [Skills] GROUP BY LOWER(LTRIM(RTRIM([Name]))) HAVING COUNT(*) > 1)
                BEGIN
                    DECLARE @list nvarchar(max) = STUFF((
                        SELECT TOP (20) N', "' + MIN([Name]) + N'" x' + CAST(COUNT(*) AS nvarchar(10))
                        FROM [Skills]
                        GROUP BY LOWER(LTRIM(RTRIM([Name])))
                        HAVING COUNT(*) > 1
                        ORDER BY MIN([Name])
                        FOR XML PATH(''), TYPE).value('.', 'nvarchar(max)'), 1, 2, N'');
                    DECLARE @msg nvarchar(2048) = LEFT(
                        N'Cannot add the unique index on skill names: these names are used more than once (ignoring case and surrounding spaces): '
                        + @list + N'. Nothing was changed. Remove or rename the extra skills (admin, Skills list), then restart the site to apply this migration again.', 2048);
                    THROW 51000, @msg, 1;
                END
                """);

            migrationBuilder.AddColumn<string>(
                name: "NameKey",
                table: "Skills",
                type: "nvarchar(100)",
                maxLength: 100,
                nullable: true,
                computedColumnSql: "LOWER(LTRIM(RTRIM([Name])))",
                stored: true);

            migrationBuilder.CreateIndex(
                name: "IX_Skills_NameKey",
                table: "Skills",
                column: "NameKey",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_Skills_NameKey",
                table: "Skills");

            migrationBuilder.DropColumn(
                name: "NameKey",
                table: "Skills");
        }
    }
}
