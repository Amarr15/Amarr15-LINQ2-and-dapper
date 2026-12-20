using System.Globalization;
using System.Text;
using LmsLinq.Data;

Console.OutputEncoding = Encoding.UTF8;

var db = LmsDb.CreateSeeded(seed: 42);
var invariant = CultureInfo.InvariantCulture;


// Q01
var readyAiCourses = db.CourseList
    .Where(course =>
        course.IsActive &&
        course.Department.Code == "AI" &&
        course.CreditHours >= 3 &&
        course.Modules.Any(module => module.IsPublished))
    .Select(course => new
    {
        course.Code,
        course.Title,
        course.CreditHours,
        PublishedModules = course.Modules.Count(module => module.IsPublished)
    })
    .OrderByDescending(courseInfo => courseInfo.CreditHours)
    .ThenBy(courseInfo => courseInfo.Title)
    .ToList();

foreach (var courseInfo in readyAiCourses)
{
    Console.WriteLine($"{courseInfo.Code} | {courseInfo.Title} | {courseInfo.CreditHours:0} | {courseInfo.PublishedModules}");
}

// Q02
var csInstructorsSpring2026 = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING" && section.Course.Department.Code == "CS")
    .SelectMany(
        section => section.Instructors,
        (section, assignment) => new
        {
            assignment.Instructor,
            SectionId = section.Id,
            section.CourseId
        })
    .GroupBy(item => item.Instructor)
    .Select(group => new
    {
        InstructorName = $"{group.Key.User.FirstName} {group.Key.User.LastName}",
        AcademicTitle = group.Key.AcademicTitle ?? "",
        Sections = group.Select(item => item.SectionId).Distinct().Count(),
        DifferentCourses = group.Select(item => item.CourseId).Distinct().Count()
    })
    .OrderByDescending(row => row.Sections)
    .ThenBy(row => row.InstructorName)
    .ToList();

foreach (var row in csInstructorsSpring2026)
{
    Console.WriteLine($"{row.InstructorName} | {row.AcademicTitle} | {row.Sections} | {row.DifferentCourses}");
}

// Q03
var termDepartmentScores = db.EnrollmentList
    .Where(enrollment => enrollment.FinalScore.HasValue)
    .GroupBy(enrollment => new
    {
        enrollment.Section.Term.StartDate,
        enrollment.Section.Term.TermCode,
        DepartmentCode = enrollment.Section.Course.Department.Code
    })
    .Where(group => group.Count() >= 50)
    .Select(group => new
    {
        group.Key.StartDate,
        group.Key.TermCode,
        group.Key.DepartmentCode,
        Graded = group.Count(),
        AverageScore = group.Average(enrollment => enrollment.FinalScore!.Value)
    })
    .OrderBy(row => row.StartDate)
    .ThenByDescending(row => row.AverageScore)
    .ToList();

foreach (var row in termDepartmentScores)
{
    Console.WriteLine($"{row.TermCode} | {row.DepartmentCode} | {row.Graded} | {row.AverageScore.ToString("0.00", invariant)}");
}

// Q04
var studentDebts = db.InvoiceList
    .AggregateBy(
        keySelector: invoice => invoice.Student,
        seed: (Invoices: 0, Owed: 0m),
        func: (accumulator, invoice) => (
            accumulator.Invoices + 1,
            accumulator.Owed + (invoice.TotalAmount - invoice.PaidAmount)))
    .Where(entry => entry.Value.Owed > 15000m)
    .OrderByDescending(entry => entry.Value.Owed)
    .ThenBy(entry => entry.Key.StudentNumber)
    .Select(entry => new
    {
        entry.Key.StudentNumber,
        StudentName = $"{entry.Key.User.FirstName} {entry.Key.User.LastName}",
        entry.Value.Invoices,
        entry.Value.Owed
    })
    .ToList();

foreach (var row in studentDebts)
{
    Console.WriteLine($"{row.StudentNumber} | {row.StudentName} | {row.Invoices} | {row.Owed.ToString("N0", invariant)}");
}

// Q05
var enrolledSpring2026StudentIds = db.EnrollmentList
    .Where(enrollment =>
        enrollment.Section.Term.TermCode == "2026-SPRING" &&
        enrollment.EnrollmentStatus.Code == "ENROLLED")
    .Select(enrollment => enrollment.StudentId)
    .ToHashSet();

var refundCandidates = db.InvoiceList
    .Where(invoice =>
        invoice.Term.TermCode == "2026-SPRING" &&
        !enrolledSpring2026StudentIds.Contains(invoice.StudentId))
    .Select(invoice => new
    {
        invoice.InvoiceNumber,
        invoice.Student.StudentNumber,
        invoice.TotalAmount,
        invoice.PaidAmount
    })
    .OrderByDescending(row => row.PaidAmount)
    .ThenBy(row => row.InvoiceNumber)
    .ToList();

foreach (var row in refundCandidates)
{
    Console.WriteLine($"{row.InvoiceNumber} | {row.StudentNumber} | {row.TotalAmount.ToString("N0", invariant)} | {row.PaidAmount.ToString("N0", invariant)}");
}

// Q06
var termInvoiceSummaries = db.AcademicTermList
    .LeftJoin(
        db.InvoiceList,
        term => term.Id,
        invoice => invoice.TermId,
        (term, invoice) => new { term, invoice })
    .GroupBy(pair => pair.term)
    .OrderBy(group => group.Key.StartDate)
    .Select(group => new
    {
        group.Key.TermCode,
        Invoices = group.Count(pair => pair.invoice is not null),
        Billed = group.Sum(pair => pair.invoice?.TotalAmount ?? 0m),
        Collected = group.Sum(pair => pair.invoice?.PaidAmount ?? 0m)
    })
    .ToList();

foreach (var row in termInvoiceSummaries)
{
    Console.WriteLine($"{row.TermCode} | {row.Invoices} | {row.Billed.ToString("N0", invariant)} | {row.Collected.ToString("N0", invariant)}");
}

// Q07
var perfectSections = db.SectionList
    .Select(section => new
    {
        Section = section,
        CompletedEnrollments = section.Enrollments
            .Where(enrollment => enrollment.EnrollmentStatus.Code == "COMPLETED" && enrollment.FinalScore.HasValue)
            .ToList()
    })
    .Where(item =>
        item.CompletedEnrollments.Count >= 10 &&
        item.CompletedEnrollments.All(enrollment => enrollment.FinalScore!.Value >= item.Section.Course.PassingScore))
    .Select(item => new
    {
        item.Section.SectionCode,
        item.Section.Term.TermCode,
        CompletedStudents = item.CompletedEnrollments.Count,
        LowestScore = item.CompletedEnrollments.Min(enrollment => enrollment.FinalScore!.Value)
    })
    .OrderBy(row => row.SectionCode)
    .ToList();

foreach (var row in perfectSections)
{
    Console.WriteLine($"{row.SectionCode} | {row.TermCode} | {row.CompletedStudents} | {row.LowestScore.ToString("0.00", invariant)}");
}

// Q08
var failedThenPassed = db.EnrollmentList
    .Where(enrollment => enrollment.FinalScore.HasValue)
    .GroupBy(enrollment => new { enrollment.Student, enrollment.Section.Course })
    .Select(group =>
    {
        var orderedAttempts = group.OrderBy(enrollment => enrollment.Section.Term.StartDate).ToList();
        var firstFailure = orderedAttempts.FirstOrDefault(enrollment => enrollment.EnrollmentStatus.Code == "FAILED");
        var laterPass = firstFailure is null
            ? null
            : orderedAttempts.FirstOrDefault(enrollment =>
                enrollment.Section.Term.StartDate > firstFailure.Section.Term.StartDate &&
                enrollment.EnrollmentStatus.Code == "COMPLETED");
        return new { group.Key.Student, group.Key.Course, FirstFailure = firstFailure, LaterPass = laterPass };
    })
    .Where(item => item.FirstFailure is not null && item.LaterPass is not null)
    .Select(item => new
    {
        item.Student.StudentNumber,
        CourseCode = item.Course.Code,
        FailedIn = item.FirstFailure!.Section.Term.TermCode,
        PassedIn = item.LaterPass!.Section.Term.TermCode,
        PassingScore = item.LaterPass!.FinalScore!.Value
    })
    .OrderBy(row => row.StudentNumber)
    .ThenBy(row => row.CourseCode)
    .ThenBy(row => row.FailedIn)
    .ThenBy(row => row.PassedIn)
    .ToList();

foreach (var row in failedThenPassed)
{
    Console.WriteLine($"{row.StudentNumber} | {row.CourseCode} | {row.FailedIn} | {row.PassedIn} | {row.PassingScore.ToString("0.00", invariant)}");
}

// Q09
var targetStudent = db.StudentList.First(student => student.StudentNumber == "S202000001");
var activeProgramMembership = targetStudent.Memberships.First(membership => membership.IsActive && !membership.IsDeleted);
var completedCourseIds = targetStudent.Enrollments
    .Where(enrollment => enrollment.EnrollmentStatus.Code == "COMPLETED")
    .Select(enrollment => enrollment.Section.CourseId)
    .ToHashSet();

var remainingRequiredCourses = activeProgramMembership.Program.ProgramCourses
    .Where(programCourse => programCourse.IsRequired)
    .ExceptBy(completedCourseIds, programCourse => programCourse.CourseId)
    .OrderBy(programCourse => programCourse.RecommendedTerm ?? byte.MaxValue)
    .ThenBy(programCourse => programCourse.Course.Code)
    .Select(programCourse => new
    {
        RecommendedTerm = programCourse.RecommendedTerm,
        programCourse.Course.Code,
        programCourse.Course.Title
    })
    .ToList();

foreach (var row in remainingRequiredCourses)
{
    Console.WriteLine($"{row.RecommendedTerm} | {row.Code} | {row.Title}");
}

// Q10
var busiestSpring2026Section = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING")
    .MaxBy(section => section.Enrollments.Count)!;

var instructorContacts = busiestSpring2026Section.Instructors
    .Select(assignment => new
    {
        Section = busiestSpring2026Section.SectionCode,
        Role = "Instructor",
        assignment.Instructor.User.Email
    })
    .OrderBy(contact => contact.Email);

var studentContacts = busiestSpring2026Section.Enrollments
    .Where(enrollment => enrollment.EnrollmentStatus.Code == "ENROLLED")
    .Select(enrollment => new
    {
        Section = busiestSpring2026Section.SectionCode,
        Role = "Student",
        enrollment.Student.User.Email
    })
    .OrderBy(contact => contact.Email);

var emailRecipients = instructorContacts
    .UnionBy(studentContacts, contact => contact.Email, StringComparer.OrdinalIgnoreCase)
    .ToList();

foreach (var row in emailRecipients)
{
    Console.WriteLine($"{row.Section} | {row.Role} | {row.Email}");
}

// Q11
var passedEnrollmentsLookup = db.EnrollmentList
    .Where(enrollment => enrollment.EnrollmentStatus.Code == "COMPLETED" && enrollment.FinalScore.HasValue)
    .ToLookup(enrollment => (enrollment.StudentId, enrollment.Section.CourseId));

var missingPrerequisites = db.EnrollmentList
    .Where(enrollment =>
        enrollment.Section.Term.TermCode == "2026-SPRING" &&
        enrollment.EnrollmentStatus.Code == "ENROLLED" &&
        enrollment.Section.Course.Department.Code == "CS")
    .SelectMany(
        enrollment => enrollment.Section.Course.Prerequisites,
        (enrollment, prerequisite) => new { enrollment, prerequisite })
    .Where(item => !passedEnrollmentsLookup[(item.enrollment.StudentId, item.prerequisite.PrerequisiteCourseId)]
        .Any(priorEnrollment => priorEnrollment.FinalScore!.Value >= item.prerequisite.MinimumGradePercent))
    .Select(item => new
    {
        item.enrollment.Student.StudentNumber,
        EnrolledCourse = item.enrollment.Section.Course.Code,
        MissingPrerequisite = item.prerequisite.PrerequisiteCourse.Code,
        MinimumGrade = item.prerequisite.MinimumGradePercent
    })
    .OrderBy(row => row.EnrolledCourse)
    .ThenBy(row => row.StudentNumber)
    .ThenBy(row => row.MissingPrerequisite)
    .ToList();

foreach (var row in missingPrerequisites)
{
    Console.WriteLine($"{row.StudentNumber} | {row.EnrolledCourse} | {row.MissingPrerequisite} | {row.MinimumGrade:0}");
}

// Q12
var spring2026SectionsById = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING")
    .ToDictionary(section => section.Id);

var overCapacitySections = db.EnrollmentList
    .Where(enrollment =>
        spring2026SectionsById.ContainsKey(enrollment.SectionId) &&
        enrollment.EnrollmentStatus.CountsTowardCapacity)
    .GroupBy(enrollment => enrollment.SectionId)
    .Select(group =>
    {
        var section = spring2026SectionsById[group.Key];
        var enrolledCount = group.Count();
        return new
        {
            section.SectionCode,
            CourseCode = section.Course.Code,
            section.Capacity,
            Enrolled = enrolledCount,
            OverBy = enrolledCount - section.Capacity
        };
    })
    .Where(row => row.OverBy > 0)
    .OrderByDescending(row => row.OverBy)
    .ThenBy(row => row.SectionCode)
    .ToList();

foreach (var row in overCapacitySections)
{
    Console.WriteLine($"{row.SectionCode} | {row.CourseCode} | {row.Capacity} | {row.Enrolled} | {row.OverBy}");
}

// Q13
var csSpring2025Grades = db.EnrollmentList
    .Where(enrollment =>
        enrollment.Section.Term.TermCode == "2025-SPRING" &&
        enrollment.Section.Course.Department.Code == "CS" &&
        !string.IsNullOrEmpty(enrollment.FinalGrade))
    .ToList();

var totalGradedCsSpring2025 = csSpring2025Grades.Count;
var gradeDistribution = csSpring2025Grades
    .CountBy(enrollment => enrollment.FinalGrade!)
    .OrderBy(entry => entry.Key)
    .Select(entry => new
    {
        Grade = entry.Key,
        Students = entry.Value,
        Percent = totalGradedCsSpring2025 == 0 ? 0m : entry.Value * 100m / totalGradedCsSpring2025
    })
    .ToList();

foreach (var row in gradeDistribution)
{
    Console.WriteLine($"{row.Grade} | {row.Students} | {row.Percent.ToString("0.0", invariant)}%");
}

// Q14
var programStudyPaths = db.ProgramList
    .Where(program => program.IsActive && !program.IsDeleted)
    .OrderBy(program => program.Code)
    .Select(program => new
    {
        program.Code,
        StudyPath = program.ProgramCourses
            .Where(programCourse => programCourse.IsRequired)
            .OrderBy(programCourse => programCourse.RecommendedTerm ?? byte.MaxValue)
            .ThenBy(programCourse => programCourse.Course.Code)
            .Take(5)
            .Select(programCourse => programCourse.Course.Code)
            .Aggregate((path, courseCode) => $"{path} → {courseCode}")
    })
    .ToList();

foreach (var row in programStudyPaths)
{
    Console.WriteLine($"{row.Code} | {row.StudyPath}");
}

// Q15
var csCourseSectionSpread = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING" && section.Course.Department.Code == "CS")
    .Select(section => new
    {
        CourseCode = section.Course.Code,
        section.SectionCode,
        Students = section.Enrollments.Count
    })
    .GroupBy(sectionInfo => sectionInfo.CourseCode)
    .Where(group => group.Count() > 1)
    .Select(group =>
    {
        var busiest = group.OrderBy(sectionInfo => sectionInfo.SectionCode).MaxBy(sectionInfo => sectionInfo.Students)!;
        var quietest = group.OrderBy(sectionInfo => sectionInfo.SectionCode).MinBy(sectionInfo => sectionInfo.Students)!;
        return new
        {
            CourseCode = group.Key,
            BusiestSection = busiest.SectionCode,
            BusiestStudents = busiest.Students,
            QuietestSection = quietest.SectionCode,
            QuietestStudents = quietest.Students
        };
    })
    .OrderBy(row => row.CourseCode)
    .ToList();

foreach (var row in csCourseSectionSpread)
{
    Console.WriteLine($"{row.CourseCode} | {row.BusiestSection} | {row.BusiestStudents} | {row.QuietestSection} | {row.QuietestStudents}");
}

// Q16
var cs101ExamHalls = db.EnrollmentList
    .Where(enrollment =>
        enrollment.Section.Course.Code == "CS101" &&
        enrollment.Section.Term.TermCode == "2026-SPRING" &&
        enrollment.EnrollmentStatus.Code == "ENROLLED")
    .Select(enrollment => enrollment.Student)
    .OrderBy(student => student.User.LastName)
    .ThenBy(student => student.User.FirstName)
    .ThenBy(student => student.StudentNumber)
    .Chunk(40)
    .Select((hallStudents, hallIndex) => new
    {
        Hall = $"Hall {hallIndex + 1}",
        SeatsUsed = hallStudents.Length,
        FirstStudent = hallStudents[0].StudentNumber,
        LastStudent = hallStudents[^1].StudentNumber
    })
    .ToList();

foreach (var row in cs101ExamHalls)
{
    Console.WriteLine($"{row.Hall} | {row.SeatsUsed} | {row.FirstStudent} | {row.LastStudent}");
}

// Q17
var rankedGpaLeaderboard = db.StudentList
    .Where(student => student.CurrentGpa.HasValue)
    .OrderByDescending(student => student.CurrentGpa!.Value)
    .ThenBy(student => student.StudentNumber)
    .Index()
    .ToList();

var leaderboardPage3 = rankedGpaLeaderboard
    .Skip(20)
    .Take(10)
    .ToList();

var rank100Entry = rankedGpaLeaderboard.ElementAtOrDefault(99);

foreach (var entry in leaderboardPage3)
{
    Console.WriteLine($"{entry.Index + 1} | {entry.Item.StudentNumber} | {entry.Item.User.FirstName} {entry.Item.User.LastName} | {entry.Item.CurrentGpa!.Value.ToString("0.00", invariant)}");
}
if (rank100Entry.Item is not null)
{
    Console.WriteLine($"{rank100Entry.Index + 1} | {rank100Entry.Item.StudentNumber} | {rank100Entry.Item.User.FirstName} {rank100Entry.Item.User.LastName} | {rank100Entry.Item.CurrentGpa!.Value.ToString("0.00", invariant)}");
}

// Q18
var mostGradedCourse = db.EnrollmentList
    .Where(enrollment => enrollment.FinalScore.HasValue)
    .GroupBy(enrollment => enrollment.Section.Course)
    .OrderByDescending(group => group.Count())
    .ThenBy(group => group.Key.Code)
    .First()
    .Key;

var last4TermAverages = db.EnrollmentList
    .Where(enrollment =>
        enrollment.Section.CourseId == mostGradedCourse.Id &&
        enrollment.FinalScore.HasValue)
    .GroupBy(enrollment => enrollment.Section.Term)
    .OrderBy(group => group.Key.StartDate)
    .Select(group => new
    {
        group.Key.TermCode,
        AverageScore = group.Average(enrollment => enrollment.FinalScore!.Value)
    })
    .TakeLast(4)
    .ToList();

var termChanges = last4TermAverages
    .Zip(last4TermAverages.Skip(1), (previousTerm, currentTerm) => new
    {
        CourseCode = mostGradedCourse.Code,
        Term = currentTerm.TermCode,
        currentTerm.AverageScore,
        Change = currentTerm.AverageScore - previousTerm.AverageScore
    })
    .ToList();

foreach (var row in termChanges)
{
    Console.WriteLine($"{row.CourseCode} | {row.Term} | {row.AverageScore.ToString("0.00", invariant)} | {row.Change.ToString("+0.00;-0.00;0.00", invariant)}");
}

// Q19
var walletPayerStudentIds = db.PaymentList
    .Where(payment => payment.PaymentMethod.Code == "WALLET")
    .Select(payment => payment.Invoice.StudentId)
    .ToHashSet();

var walletStudentsWithOpenInvoices = db.InvoiceList
    .Where(invoice =>
        walletPayerStudentIds.Contains(invoice.StudentId) &&
        invoice.TotalAmount > invoice.PaidAmount)
    .GroupBy(invoice => invoice.Student)
    .Select(group => new
    {
        group.Key.StudentNumber,
        StudentName = $"{group.Key.User.FirstName} {group.Key.User.LastName}",
        OpenInvoices = group.Count(),
        Remaining = group.Sum(invoice => invoice.TotalAmount - invoice.PaidAmount)
    })
    .OrderByDescending(row => row.Remaining)
    .ThenBy(row => row.StudentNumber)
    .ToList();

foreach (var row in walletStudentsWithOpenInvoices)
{
    Console.WriteLine($"{row.StudentNumber} | {row.StudentName} | {row.OpenInvoices} | {row.Remaining.ToString("N0", invariant)}");
}

// Q20
var atRiskStudents = db.EnrollmentList
    .OrderByDescending(enrollment => enrollment.EnrolledAtUtc)
    .ThenByDescending(enrollment => enrollment.Id)
    .DistinctBy(enrollment => enrollment.StudentId)
    .Where(enrollment => enrollment.EnrollmentStatus.Code is "DROPPED" or "WITHDRAWN")
    .Select(enrollment => new
    {
        enrollment.Student.StudentNumber,
        CourseCode = enrollment.Section.Course.Code,
        Status = enrollment.EnrollmentStatus.Name,
        EnrolledOn = enrollment.EnrolledAtUtc
    })
    .OrderBy(row => row.StudentNumber)
    .ToList();

foreach (var row in atRiskStudents)
{
    Console.WriteLine($"{row.StudentNumber} | {row.CourseCode} | {row.Status} | {row.EnrolledOn:yyyy-MM-dd}");
}

// Q21
var highAbsenceEnrollments = db.AttendanceRecordList
    .Where(record => record.Enrollment.Section.Term.TermCode == "2026-SPRING")
    .GroupBy(record => record.Enrollment)
    .Select(group =>
    {
        var sessions = group.Count();
        var absences = group.Count(record => !record.AttendanceStatus.CountsAsPresent);
        return new
        {
            group.Key.Student.StudentNumber,
            Section = group.Key.Section.SectionCode,
            Sessions = sessions,
            Absences = absences,
            AbsenceRate = sessions == 0 ? 0m : absences * 100m / sessions
        };
    })
    .Where(row => row.Sessions >= 6 && row.AbsenceRate > 25m)
    .OrderByDescending(row => row.AbsenceRate)
    .ThenBy(row => row.StudentNumber)
    .ThenBy(row => row.Section)
    .ToList();

foreach (var row in highAbsenceEnrollments)
{
    Console.WriteLine($"{row.StudentNumber} | {row.Section} | {row.Sessions} | {row.Absences} | {row.AbsenceRate.ToString("0", invariant)}%");
}

// Q22
var hardestQuestions = db.AttemptAnswerList
    .Where(answer => answer.SelectedChoiceId.HasValue)
    .GroupBy(answer => answer.Question)
    .Where(group => group.Count() >= 50)
    .Select(group =>
    {
        var answers = group.Count();
        var correctCount = group.Count(answer => answer.SelectedChoice is { IsCorrect: true });
        var promptPreview = group.Key.Prompt.Length > 30
            ? $"{group.Key.Prompt[..30]}…"
            : group.Key.Prompt;
        return new
        {
            QuestionId = group.Key.Id,
            Prompt = promptPreview,
            Answers = answers,
            CorrectPercent = correctCount * 100m / answers
        };
    })
    .OrderBy(row => row.CorrectPercent)
    .ThenBy(row => row.QuestionId)
    .Take(10)
    .ToList();

foreach (var row in hardestQuestions)
{
    Console.WriteLine($"{row.QuestionId} | {row.Prompt} | {row.Answers} | {row.CorrectPercent.ToString("0.0", invariant)}%");
}

// Q23
var instructorWorkloads = db.SectionInstructorList
    .Where(assignment => assignment.Section.Term.TermCode == "2026-SPRING")
    .GroupBy(assignment => assignment.Instructor)
    .Select(group =>
    {
        var distinctSections = group.Select(assignment => assignment.Section).DistinctBy(section => section.Id).ToList();
        return new
        {
            group.Key.EmployeeNumber,
            Instructor = $"{group.Key.User.FirstName} {group.Key.User.LastName}",
            CreditHours = distinctSections.Sum(section => section.Course.CreditHours),
            Sections = distinctSections.Count,
            Students = distinctSections.Sum(section => section.Enrollments.Count(enrollment => enrollment.EnrollmentStatus.Code == "ENROLLED"))
        };
    })
    .Where(row => row.CreditHours > 12)
    .OrderByDescending(row => row.CreditHours)
    .ThenByDescending(row => row.Students)
    .ThenBy(row => row.Instructor)
    .ToList();

foreach (var row in instructorWorkloads)
{
    Console.WriteLine($"{row.EmployeeNumber} | {row.Instructor} | {row.CreditHours:0} | {row.Sections} | {row.Students}");
}

// Q24
var paymentsByMonth2025 = db.PaymentList
    .Where(payment => payment.PaidAtUtc.HasValue && payment.PaidAtUtc.Value.Year == 2025)
    .ToLookup(payment => payment.PaidAtUtc!.Value.Month, payment => payment.Amount);

var runningTotal2025 = 0m;
var monthlyCollections2025 = Enumerable.Range(1, 12)
    .Select(monthNumber =>
    {
        var collected = paymentsByMonth2025[monthNumber].Sum();
        runningTotal2025 += collected;
        var monthLabel = new DateOnly(2025, monthNumber, 1).ToString("MMM", invariant);
        return new
        {
            Month = monthLabel,
            Collected = collected,
            RunningTotal = runningTotal2025
        };
    })
    .ToList();

foreach (var row in monthlyCollections2025)
{
    Console.WriteLine($"{row.Month} | {row.Collected.ToString("N0", invariant)} | {row.RunningTotal.ToString("N0", invariant)}");
}

// Q25
var studentsPassedAllFirstTerm = db.ProgramMembershipList
    .Where(membership => membership.IsActive && !membership.IsDeleted)
    .Select(membership => new
    {
        membership.Program,
        membership.Student,
        FirstTermCourses = membership.Program.ProgramCourses
            .Where(programCourse => programCourse.IsRequired && programCourse.RecommendedTerm == 1)
            .Select(programCourse => programCourse.Course)
            .ToList()
    })
    .Where(item =>
        item.FirstTermCourses.Count > 0 &&
        item.FirstTermCourses.All(course => item.Student.Enrollments.Any(enrollment =>
            enrollment.Section.CourseId == course.Id &&
            enrollment.EnrollmentStatus.Code == "COMPLETED" &&
            enrollment.FinalScore.HasValue &&
            enrollment.FinalScore.Value >= course.PassingScore)))
    .Select(item => new
    {
        ProgramCode = item.Program.Code,
        item.Student.StudentNumber,
        StudentName = $"{item.Student.User.FirstName} {item.Student.User.LastName}",
        FirstTermCourseCount = item.FirstTermCourses.Count
    })
    .OrderBy(row => row.ProgramCode)
    .ThenBy(row => row.StudentNumber)
    .ToList();

foreach (var row in studentsPassedAllFirstTerm)
{
    Console.WriteLine($"{row.ProgramCode} | {row.StudentNumber} | {row.StudentName} | {row.FirstTermCourseCount}");
}
