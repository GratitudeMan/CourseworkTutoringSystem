namespace HomeworkTutor.Infrastructure.Llm;

public interface ISecretProtector
{
    string Protect(string plainText);
    string Unprotect(string cipherText);
}
