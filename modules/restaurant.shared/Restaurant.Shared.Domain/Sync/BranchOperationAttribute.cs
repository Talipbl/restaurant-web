using System;

namespace Restaurant.Shared.Sync;

/// <summary>
/// Şube kutusunda komut yazmayan, ama zamanını kutunun bulutla hizalı saatinden alması gereken
/// uygulama servisi işlemi. İşlemin sonucu buluta olay olarak gider; zamanı Sync modülünün kutu
/// interceptor'ı kurar (<see cref="OperationTime"/>).
/// </summary>
[AttributeUsage(AttributeTargets.Method, AllowMultiple = false, Inherited = true)]
public sealed class BranchOperationAttribute : Attribute
{
}
