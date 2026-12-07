using Microsoft.EntityFrameworkCore;
using ProcureFlow.Business.Common;
using ProcureFlow.Business.Security;
using ProcureFlow.DataAccess.Repositories;
using ProcureFlow.Entities.Organization;

namespace ProcureFlow.Business.Services;

public class AuthService
{
    private readonly IRepository<Employee> _employees;
    private readonly IPasswordHasher _hasher;
    private readonly UserSession _session;

    public AuthService(IRepository<Employee> employees, IPasswordHasher hasher, UserSession session)
    {
        _employees = employees;
        _hasher = hasher;
        _session = session;
    }

    /// <summary>Kullanıcı adı ve parolayı doğrular, başarılıysa oturumu açar.</summary>
    public async Task<Employee> LoginAsync(string username, string password)
    {
        if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
            throw new BusinessRuleException("Kullanıcı adı ve parola girilmelidir.");

        var employee = await _employees.Query()
            .Include(e => e.Department)
            .FirstOrDefaultAsync(e => e.Username == username.Trim());

        // Hangi bilginin yanlış olduğu bilinçli olarak söylenmez (kullanıcı adı tahminini zorlaştırır).
        if (employee is null || !_hasher.Verify(password, employee.PasswordHash))
            throw new BusinessRuleException("Kullanıcı adı veya parola hatalı.");

        if (!employee.IsActive)
            throw new BusinessRuleException("Hesabınız pasif durumda. Yöneticinizle iletişime geçin.");

        _session.SignIn(employee);
        return employee;
    }

    public void Logout() => _session.SignOut();
}
