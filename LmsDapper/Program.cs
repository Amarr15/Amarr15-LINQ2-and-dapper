using System.Data;
using System.Globalization;
using System.Text;
using System.Text.Json;
using ClosedXML.Excel;
using Dapper;
using LmsDapper;
using Microsoft.Data.SqlClient;

Console.OutputEncoding = Encoding.UTF8;
StudentBulkUpdater.Initialize();

var invariant = CultureInfo.InvariantCulture;

var appSettingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
if (!File.Exists(appSettingsPath))
    appSettingsPath = Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");

using var settingsDoc = JsonDocument.Parse(File.ReadAllText(appSettingsPath));
var connectionString = settingsDoc.RootElement
    .GetProperty("ConnectionStrings")
    .GetProperty("LmsDatabase")
    .GetString()
    ?? throw new InvalidOperationException("ConnectionStrings:LmsDatabase is missing from appsettings.json.");

var excelRelativePath = settingsDoc.RootElement
    .GetProperty("Paths")
    .GetProperty("StudentUpdatesExcel")
    .GetString() ?? "../LmsLinq/student-updates.xlsx";

var excelPath = Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), excelRelativePath));
if (!File.Exists(excelPath))
    excelPath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", excelRelativePath));






// D01
await SearchCoursesAsync(departmentCode: "CS", titleText: "data", minHours: 3m, pageNumber: 1, pageSize: 10);
await SearchCoursesAsync(departmentCode: null, titleText: null, minHours: null, pageNumber: 2, pageSize: 10);

async Task SearchCoursesAsync(string? departmentCode, string? titleText, decimal? minHours, int pageNumber, int pageSize)
{
    using var connection = new SqlConnection(connectionString);

    var parameters = new DynamicParameters();
    var whereClauses = new List<string> { "1 = 1" };

    if (!string.IsNullOrWhiteSpace(departmentCode))
    {
        whereClauses.Add("d.Code = @DepartmentCode");
        parameters.Add("DepartmentCode", departmentCode.Trim());
    }

    if (!string.IsNullOrWhiteSpace(titleText))
    {
        whereClauses.Add("c.Title LIKE @TitlePattern");
        parameters.Add("TitlePattern", $"%{titleText.Trim()}%");
    }

    if (minHours.HasValue)
    {
        whereClauses.Add("c.CreditHours >= @MinHours");
        parameters.Add("MinHours", minHours.Value);
    }

    parameters.Add("Offset", (pageNumber - 1) * pageSize);
    parameters.Add("PageSize", pageSize);

    var sql = $"""
        SELECT c.Code, c.Title, c.CreditHours, d.Name AS DepartmentName
        FROM academic.Courses AS c
        INNER JOIN academic.Departments AS d ON d.Id = c.DepartmentId
        WHERE {string.Join(" AND ", whereClauses)}
        ORDER BY c.Title
        OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
        """;

    var courses = (await connection.QueryAsync<CourseRow>(sql, parameters)).ToList();
    foreach (var course in courses)
    {
        Console.WriteLine($"{pageNumber} | {course.Code} | {course.Title} | {course.CreditHours:0.##} | {course.DepartmentName}");
    }
}







// D02
string existingEmail;
using (var connection = new SqlConnection(connectionString))
{
    existingEmail = await connection.QueryFirstAsync<string>(
        "SELECT TOP 1 Email FROM [identity].Users WHERE IsDeleted = 0 ORDER BY Id;");
}

foreach (var candidateEmail in new[] { existingEmail, "ghost@simulation.academy" })
{
    using var connection = new SqlConnection(connectionString);
    var user = await connection.QuerySingleOrDefaultAsync<LoginUser>(
        """
        SELECT Id, FirstName, Status
        FROM [identity].Users
        WHERE Email = @Email AND IsDeleted = 0;
        """,
        new { Email = candidateEmail });

    Console.WriteLine(user is null
        ? "wrong e-mail or password"
        : $"welcome {user.FirstName}");
}

// D03
int cs999Id = 0;
for (var run = 1; run <= 2; run++)
{
    using var connection = new SqlConnection(connectionString);
    var existingId = await connection.QueryFirstOrDefaultAsync<int?>(
        "SELECT Id FROM academic.Courses WHERE Code = @Code;",
        new { Code = "CS999" });

    if (existingId.HasValue)
    {
        cs999Id = existingId.Value;
        Console.WriteLine($"run {run} | CS999 already exists (Id {existingId.Value})");
    }
    else
    {
        var csDepartmentId = await connection.QuerySingleAsync<int>(
            "SELECT Id FROM academic.Departments WHERE Code = @Code;",
            new { Code = "CS" });

        cs999Id = await connection.ExecuteScalarAsync<int>(
            """
            INSERT INTO academic.Courses (DepartmentId, Code, Title, CreditHours, PassingScore, IsActive)
            OUTPUT INSERTED.Id
            VALUES (@DepartmentId, @Code, @Title, @CreditHours, @PassingScore, @IsActive);
            """,
            new
            {
                DepartmentId = csDepartmentId,
                Code = "CS999",
                Title = "Cloud Security",
                CreditHours = 3m,
                PassingScore = 60m,
                IsActive = true
            });

        Console.WriteLine($"run {run} | created CS999, Id {cs999Id}");
    }
}

// D04
AcademicTermRow currentTerm;
using (var connection = new SqlConnection(connectionString))
{
    currentTerm = await connection.QueryFirstAsync<AcademicTermRow>(
        """
        SELECT TOP 1 Id, TermCode, Name, StartDate, Status
        FROM delivery.AcademicTerms
        WHERE Status = @Status
        ORDER BY StartDate DESC, Id DESC;
        """,
        new { Status = 1 });

    Console.WriteLine($"{currentTerm.TermCode} | {currentTerm.Name}");
}

// D05
using (var connection = new SqlConnection(connectionString))
{
    var dashboard = await connection.QuerySingleAsync<Dashboard>(
        """
        SELECT
            (SELECT COUNT(*)
             FROM [identity].StudentProfiles AS sp
             INNER JOIN [identity].Users AS u ON u.Id = sp.UserId
             WHERE u.Status = @ActiveUserStatus AND u.IsDeleted = 0) AS ActiveStudents,
            (SELECT COUNT(*)
             FROM delivery.Sections AS s
             WHERE s.TermId = @TermId AND s.Status = @OpenSectionStatus) AS OpenSections,
            (SELECT COUNT(*)
             FROM finance.Invoices AS i
             WHERE i.PaidAmount < i.TotalAmount) AS UnpaidInvoices;
        """,
        new
        {
            ActiveUserStatus = 1,
            TermId = currentTerm.Id,
            OpenSectionStatus = 1
        });

    Console.WriteLine($"{dashboard.ActiveStudents:N0} | {dashboard.OpenSections:N0} | {dashboard.UnpaidInvoices:N0}");
}

// D06
using (var connection = new SqlConnection(connectionString))
{
    var overdueAmount = await connection.ExecuteScalarAsync<decimal>(
        """
        SELECT COALESCE(SUM(TotalAmount - PaidAmount), 0)
        FROM finance.Invoices
        WHERE PaidAmount < TotalAmount
          AND DueAtUtc IS NOT NULL
          AND DueAtUtc < @NowUtc;
        """,
        new { NowUtc = DateTime.UtcNow });

    Console.WriteLine(overdueAmount.ToString("N2", invariant));
}

// D07
using (var connection = new SqlConnection(connectionString))
{
    var sectionWithAnnouncement = await connection.QueryFirstOrDefaultAsync<SectionBrief>(
        """
        SELECT TOP 1 s.Id, s.SectionCode
        FROM delivery.Sections AS s
        INNER JOIN communication.Announcements AS a ON a.SectionId = s.Id
        WHERE a.PublishedAtUtc IS NOT NULL
        ORDER BY s.Id;
        """);

    var sectionWithoutAnnouncement = await connection.QueryFirstOrDefaultAsync<SectionBrief>(
        """
        SELECT TOP 1 s.Id, s.SectionCode
        FROM delivery.Sections AS s
        WHERE NOT EXISTS (
            SELECT 1
            FROM communication.Announcements AS a
            WHERE a.SectionId = s.Id AND a.PublishedAtUtc IS NOT NULL
        )
        ORDER BY s.Id;
        """);

    foreach (var section in new[] { sectionWithAnnouncement, sectionWithoutAnnouncement })
    {
        if (section is null) continue;

        var announcement = await connection.QueryFirstOrDefaultAsync<AnnouncementRow>(
            """
            SELECT TOP 1 PublishedAtUtc, Title
            FROM communication.Announcements
            WHERE SectionId = @SectionId
              AND PublishedAtUtc IS NOT NULL
            ORDER BY PublishedAtUtc DESC, Id DESC;
            """,
            new { SectionId = section.Id });

        Console.WriteLine(announcement is null
            ? $"{section.SectionCode} | | No announcements yet"
            : $"{section.SectionCode} | {announcement.PublishedAtUtc:yyyy-MM-dd HH:mm:ss} | {announcement.Title}");
    }
}

// D08
using (var connection = new SqlConnection(connectionString))
{
    var termStats = (await connection.QueryAsync<TermStats>(
        """
        SELECT
            t.TermCode,
            SUM(CASE WHEN es.Code = @EnrolledCode THEN 1 ELSE 0 END) AS Enrolled,
            SUM(CASE WHEN es.Code = @CompletedCode THEN 1 ELSE 0 END) AS Completed,
            SUM(CASE WHEN es.Code = @FailedCode THEN 1 ELSE 0 END) AS Failed,
            AVG(e.FinalScore) AS AverageScore
        FROM delivery.Enrollments AS e
        INNER JOIN delivery.Sections AS s ON s.Id = e.SectionId
        INNER JOIN academic.Courses AS c ON c.Id = s.CourseId
        INNER JOIN delivery.AcademicTerms AS t ON t.Id = s.TermId
        INNER JOIN ref.EnrollmentStatuses AS es ON es.Id = e.EnrollmentStatusId
        WHERE c.Code = @CourseCode
        GROUP BY t.TermCode, t.StartDate
        HAVING COUNT(*) >= @MinEnrollments
        ORDER BY t.StartDate;
        """,
        new
        {
            CourseCode = "CS101",
            EnrolledCode = "ENROLLED",
            CompletedCode = "COMPLETED",
            FailedCode = "FAILED",
            MinEnrollments = 20
        })).ToList();

    foreach (var stat in termStats)
    {
        var averageDisplay = stat.AverageScore.HasValue
            ? stat.AverageScore.Value.ToString("0.00", invariant)
            : "N/A";
        Console.WriteLine($"{stat.TermCode} | {stat.Enrolled} | {stat.Completed} | {stat.Failed} | {averageDisplay}");
    }
}

// D09
using (var connection = new SqlConnection(connectionString))
{
    var sectionsWithCourses = (await connection.QueryAsync<SectionRow, CourseEntity, SectionRow>(
        """
        SELECT
            s.Id,
            s.CourseId,
            s.TermId,
            s.SectionCode,
            s.Capacity,
            c.Id,
            c.Code,
            c.Title,
            c.CreditHours
        FROM delivery.Sections AS s
        INNER JOIN academic.Courses AS c ON c.Id = s.CourseId
        WHERE s.TermId = @TermId
        ORDER BY s.SectionCode;
        """,
        map: (section, course) =>
        {
            section.Course = course;
            return section;
        },
        param: new { TermId = currentTerm.Id },
        splitOn: "Id")).ToList();

    foreach (var section in sectionsWithCourses.Take(15))
    {
        Console.WriteLine($"{section.SectionCode} | {section.Course.Title}");
    }
    if (sectionsWithCourses.Count > 15)
    {
        Console.WriteLine($"... ({sectionsWithCourses.Count - 15} more sections, total={sectionsWithCourses.Count})");
    }
}

// D10
using (var connection = new SqlConnection(connectionString))
{
    var moduleRows = new List<object>
    {
        new { CourseId = cs999Id, Title = "Introduction", SortOrder = (short)1, IsPublished = true },
        new { CourseId = cs999Id, Title = "Threat Models", SortOrder = (short)2, IsPublished = true },
        new { CourseId = cs999Id, Title = "Cloud IAM", SortOrder = (short)3, IsPublished = true },
        new { CourseId = cs999Id, Title = "Final Project", SortOrder = (short)4, IsPublished = true }
    };

    var existingModuleCount = await connection.ExecuteScalarAsync<int>(
        "SELECT COUNT(*) FROM content.CourseModules WHERE CourseId = @CourseId;",
        new { CourseId = cs999Id });

    if (existingModuleCount == 0)
    {
        var added = await connection.ExecuteAsync(
            """
            INSERT INTO content.CourseModules (CourseId, Title, SortOrder, IsPublished)
            VALUES (@CourseId, @Title, @SortOrder, @IsPublished);
            """,
            moduleRows);
        Console.WriteLine($"{added} modules added");
    }
    else
    {
        Console.WriteLine($"CS999 already has {existingModuleCount} modules (skipped re-insert)");
    }
}

// D11
var codesToRetire = new[] { "CS999", "OLD101", "OLD102" };
for (var run = 1; run <= 2; run++)
{
    using var connection = new SqlConnection(connectionString);
    var retiredCount = await connection.ExecuteAsync(
        """
        UPDATE academic.Courses
        SET IsActive = 0
        WHERE Code IN @Codes AND IsActive = 1;
        """,
        new { Codes = codesToRetire });

    var noun = retiredCount == 1 ? "course" : "courses";
    Console.WriteLine($"run {run} | {retiredCount} {noun} retired");
}




// D12
using (var connection = new SqlConnection(connectionString))
{
    await connection.OpenAsync();

    var cashierUserId = await connection.QueryFirstAsync<long>(
        "SELECT TOP 1 Id FROM [identity].Users WHERE IsDeleted = 0 ORDER BY Id;");
    var cashMethodId = await connection.QuerySingleAsync<byte>(
        "SELECT Id FROM ref.PaymentMethods WHERE Code = @Code;",
        new { Code = "CASH" });

    var oldestUnpaid = await connection.QueryFirstAsync<InvoiceBrief>(
        """
        SELECT TOP 1 Id, TotalAmount, PaidAmount, CurrencyCode
        FROM finance.Invoices
        WHERE PaidAmount < TotalAmount
        ORDER BY COALESCE(DueAtUtc, CreatedAtUtc), Id;
        """);

    // Try 1 pay 500 EGP (or remaining amount if less than 500)
    var validPaymentAmount = Math.Min(500m, oldestUnpaid.TotalAmount - oldestUnpaid.PaidAmount);
    using (var tx = connection.BeginTransaction())
    {
        var paymentId = await connection.ExecuteScalarAsync<long>(
            """
            INSERT INTO finance.Payments
                (InvoiceId, PaymentMethodId, Amount, CurrencyCode, ExternalReference, PaidAtUtc, CreatedByUserId, Kind, Status)
            OUTPUT INSERTED.Id
            VALUES
                (@InvoiceId, @PaymentMethodId, @Amount, @CurrencyCode, @ExternalReference, @PaidAtUtc, @CreatedByUserId, @Kind, @Status);
            """,
            new
            {
                InvoiceId = oldestUnpaid.Id,
                PaymentMethodId = cashMethodId,
                Amount = validPaymentAmount,
                CurrencyCode = oldestUnpaid.CurrencyCode,
                ExternalReference = $"CASH-D12-{Guid.NewGuid():N}"[..24],
                PaidAtUtc = DateTime.UtcNow,
                CreatedByUserId = cashierUserId,
                Kind = (byte)1,
                Status = (byte)2
            },
            transaction: tx);

        var rowsUpdated = await connection.ExecuteAsync(
            """
            UPDATE finance.Invoices
            SET PaidAmount = PaidAmount + @Amount,
                Status = CASE WHEN PaidAmount + @Amount >= TotalAmount THEN 4 ELSE Status END
            WHERE Id = @InvoiceId
              AND PaidAmount + @Amount <= TotalAmount;
            """,
            new { InvoiceId = oldestUnpaid.Id, Amount = validPaymentAmount },
            transaction: tx);

        if (rowsUpdated != 1)
        {
            tx.Rollback();
            Console.WriteLine("pay 500 | rolled back: invoice row was not updated");
        }
        else
        {
            var remaining = await connection.ExecuteScalarAsync<decimal>(
                "SELECT TotalAmount - PaidAmount FROM finance.Invoices WHERE Id = @InvoiceId;",
                new { InvoiceId = oldestUnpaid.Id },
                transaction: tx);
            tx.Commit();
            Console.WriteLine($"pay 500 | payment {paymentId} recorded, remaining {remaining.ToString("N2", invariant)} EGP");
        }
    }

    // Try 2 attempt to pay more than what is left — must roll back completely
    var remainingBeforeOverpay = await connection.ExecuteScalarAsync<decimal>(
        "SELECT TotalAmount - PaidAmount FROM finance.Invoices WHERE Id = @InvoiceId;",
        new { InvoiceId = oldestUnpaid.Id });
    var tooMuchAmount = remainingBeforeOverpay + 1000m;

    using (var tx = connection.BeginTransaction())
    {
        await connection.ExecuteScalarAsync<long>(
            """
            INSERT INTO finance.Payments
                (InvoiceId, PaymentMethodId, Amount, CurrencyCode, ExternalReference, PaidAtUtc, CreatedByUserId, Kind, Status)
            OUTPUT INSERTED.Id
            VALUES
                (@InvoiceId, @PaymentMethodId, @Amount, @CurrencyCode, @ExternalReference, @PaidAtUtc, @CreatedByUserId, @Kind, @Status);
            """,
            new
            {
                InvoiceId = oldestUnpaid.Id,
                PaymentMethodId = cashMethodId,
                Amount = tooMuchAmount,
                CurrencyCode = oldestUnpaid.CurrencyCode,
                ExternalReference = $"OVER-D12-{Guid.NewGuid():N}"[..24],
                PaidAtUtc = DateTime.UtcNow,
                CreatedByUserId = cashierUserId,
                Kind = (byte)1,
                Status = (byte)2
            },
            transaction: tx);

        var rowsUpdated = await connection.ExecuteAsync(
            """
            UPDATE finance.Invoices
            SET PaidAmount = PaidAmount + @Amount,
                Status = CASE WHEN PaidAmount + @Amount >= TotalAmount THEN 4 ELSE Status END
            WHERE Id = @InvoiceId
              AND PaidAmount + @Amount <= TotalAmount;
            """,
            new { InvoiceId = oldestUnpaid.Id, Amount = tooMuchAmount },
            transaction: tx);

        if (rowsUpdated != 1)
        {
            tx.Rollback();
            Console.WriteLine("pay too much | rolled back: payment is more than the remaining amount");
        }
        else
        {
            tx.Commit();
            Console.WriteLine("pay too much | unexpected commit");
        }
    }
}



// B01
using (var connection = new SqlConnection(connectionString))
{
    await connection.OpenAsync();

    var userIds = (await connection.QueryAsync<long>(
        "SELECT Id FROM [identity].Users ORDER BY Id;")).ToList();

    var loginCountBefore = await connection.ExecuteScalarAsync<int>(
        "SELECT COUNT(*) FROM operations.AuditLogs WHERE ActionCode = @ActionCode;",
        new { ActionCode = "LOGIN" });
    Console.WriteLine($"before | LOGIN rows: {loginCountBefore:N0}");

    const int totalEvents = 50_000;
    const int batchSize = 5_000;
    var startUtc = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    var table = new DataTable();
    table.Columns.Add("OccurredAtUtc", typeof(DateTime));
    table.Columns.Add("ActorUserId", typeof(long));
    table.Columns.Add("ActionCode", typeof(string));
    table.Columns.Add("EntitySchema", typeof(string));
    table.Columns.Add("EntityName", typeof(string));
    table.Columns.Add("EntityKey", typeof(string));

    table.BeginLoadData();
    for (var eventIndex = 0; eventIndex < totalEvents; eventIndex++)
    {
        var userId = userIds[eventIndex % userIds.Count];
        table.Rows.Add(
            startUtc.AddMinutes(eventIndex),
            userId,
            "LOGIN",
            "identity",
            "Users",
            userId.ToString(invariant));
    }
    table.EndLoadData();

    using (var tx = connection.BeginTransaction())
    {
        using var bulkCopy = new SqlBulkCopy(connection, SqlBulkCopyOptions.Default, tx)
        {
            DestinationTableName = "operations.AuditLogs",
            BatchSize = batchSize,
            BulkCopyTimeout = 300
        };

        bulkCopy.ColumnMappings.Add("OccurredAtUtc", "OccurredAtUtc");
        bulkCopy.ColumnMappings.Add("ActorUserId", "ActorUserId");
        bulkCopy.ColumnMappings.Add("ActionCode", "ActionCode");
        bulkCopy.ColumnMappings.Add("EntitySchema", "EntitySchema");
        bulkCopy.ColumnMappings.Add("EntityName", "EntityName");
        bulkCopy.ColumnMappings.Add("EntityKey", "EntityKey");

        await bulkCopy.WriteToServerAsync(table);
        tx.Commit();
    }

    Console.WriteLine($"copy | {totalEvents:N0} rows copied in {totalEvents / batchSize} batches");

    var loginCountAfter = await connection.ExecuteScalarAsync<int>(
        "SELECT COUNT(*) FROM operations.AuditLogs WHERE ActionCode = @ActionCode;",
        new { ActionCode = "LOGIN" });
    Console.WriteLine($"after | LOGIN rows: {loginCountAfter:N0}");
}




// B02
using (var connection = new SqlConnection(connectionString))
{
    await connection.OpenAsync();

    var existingStudents = (await connection.QueryAsync<ExistingStudentGpa>(
        "SELECT StudentNumber, CurrentGpa FROM [identity].StudentProfiles;")).ToList();

    var existingStudentNumbers = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
    var currentGpaByNumber = new Dictionary<string, decimal?>(StringComparer.OrdinalIgnoreCase);
    foreach (var student in existingStudents)
    {
        var trimmed = student.StudentNumber.Trim();
        existingStudentNumbers.Add(trimmed);
        currentGpaByNumber[trimmed] = student.CurrentGpa;
    }

    var updatesByStudentNumber = new Dictionary<string, StudentProfileUpdate>(StringComparer.OrdinalIgnoreCase);
    var totalDataRows = 0;
    var rejectedUnknown = 0;
    var rejectedInvalidGpa = 0;
    var duplicatesRemoved = 0;

    using (var workbook = new XLWorkbook(excelPath))
    {
        var worksheet = workbook.Worksheet("Students");
        var lastRowNumber = worksheet.LastRowUsed()?.RowNumber() ?? 1;

        for (var rowNumber = 2; rowNumber <= lastRowNumber; rowNumber++)
        {
            var studentNumber = worksheet.Cell(rowNumber, 1).GetString().Trim();
            var gpaCell = worksheet.Cell(rowNumber, 2);
            var phoneRaw = worksheet.Cell(rowNumber, 3).GetString().Trim();
            var phone = string.IsNullOrEmpty(phoneRaw) ? null : phoneRaw;

            if (string.IsNullOrEmpty(studentNumber) && gpaCell.IsEmpty() && phone is null)
                continue;

            totalDataRows++;

            if (!existingStudentNumbers.Contains(studentNumber))
            {
                rejectedUnknown++;
                Console.WriteLine($"Rejected row {rowNumber}: unknown StudentNumber '{studentNumber}'");
                continue;
            }

            decimal? resolvedGpa;
            if (gpaCell.IsEmpty() || string.IsNullOrWhiteSpace(gpaCell.GetString()))
            {
                // Empty GPA keep the current database GPA update phone only
                resolvedGpa = currentGpaByNumber[studentNumber];
            }
            else if (gpaCell.DataType == XLDataType.Number)
            {
                var numericGpa = (decimal)gpaCell.GetDouble();
                if (numericGpa < 0m || numericGpa > 4m)
                {
                    rejectedInvalidGpa++;
                    Console.WriteLine($"Rejected row {rowNumber}: invalid GPA '{numericGpa}'");
                    continue;
                }
                resolvedGpa = Math.Round(numericGpa, 2);
            }
            else if (decimal.TryParse(gpaCell.GetString().Trim(), NumberStyles.Number, invariant, out var parsedGpa)
                     && parsedGpa >= 0m && parsedGpa <= 4m)
            {
                resolvedGpa = Math.Round(parsedGpa, 2);
            }
            else
            {
                rejectedInvalidGpa++;
                Console.WriteLine($"Rejected row {rowNumber}: invalid GPA '{gpaCell.GetString().Trim()}'");
                continue;
            }

            if (updatesByStudentNumber.ContainsKey(studentNumber))
            {
                duplicatesRemoved++;
            }

            updatesByStudentNumber[studentNumber] = new StudentProfileUpdate
            {
                StudentNumber = studentNumber,
                CurrentGpa = resolvedGpa,
                EmergencyContactPhone = phone
            };
        }
    }

    var updatesToApply = updatesByStudentNumber.Values.ToList();
    var totalRejected = rejectedUnknown + rejectedInvalidGpa;

    int updatedInDatabase;
    using (var tx = connection.BeginTransaction())
    {
        updatedInDatabase = await StudentBulkUpdater.BulkUpdateStudentsAsync(
            connection: connection,
            tableName: "[identity].[StudentProfiles]",
            entities: updatesToApply,
            transaction: tx,
            batchSize: 5000,
            bulkCopyTimeout: 300);
        tx.Commit();
    }

    Console.WriteLine($"Rows in file | {totalDataRows:N0}");
    Console.WriteLine($"Rejected | {totalRejected:N0} ({rejectedUnknown} unknown student number, {rejectedInvalidGpa} invalid GPA)");
    Console.WriteLine($"Duplicates removed | {duplicatesRemoved:N0}");
    Console.WriteLine($"Sent to database | {updatesToApply.Count:N0}");
    Console.WriteLine($"Updated in database | {updatedInDatabase:N0}");
}



sealed record CourseRow(string Code, string Title, decimal CreditHours, string DepartmentName);
sealed record LoginUser(long Id, string FirstName, byte Status);
sealed record AcademicTermRow(int Id, string TermCode, string Name, DateTime StartDate, byte Status);
sealed record Dashboard(int ActiveStudents, int OpenSections, int UnpaidInvoices);
sealed record SectionBrief(long Id, string SectionCode);
sealed record AnnouncementRow(DateTime PublishedAtUtc, string Title);
sealed record TermStats(string TermCode, int Enrolled, int Completed, int Failed, decimal? AverageScore);
sealed record InvoiceBrief(long Id, decimal TotalAmount, decimal PaidAmount, string CurrencyCode);
sealed record ExistingStudentGpa(string StudentNumber, decimal? CurrentGpa);

sealed class CourseEntity
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string Title { get; set; } = "";
    public decimal CreditHours { get; set; }
}

sealed class SectionRow
{
    public long Id { get; set; }
    public int CourseId { get; set; }
    public int TermId { get; set; }
    public string SectionCode { get; set; } = "";
    public short Capacity { get; set; }
    public CourseEntity Course { get; set; } = null!;
}
