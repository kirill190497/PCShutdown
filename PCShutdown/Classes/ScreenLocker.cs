using System;
using System.Security.Cryptography;
using System.Text;

namespace PCShutdown.Classes
{
    /// <summary>
    /// Rules shared by the web API and the desktop lock screen. The same PIN
    /// is set when locking and is required to unlock on the computer itself.
    /// </summary>
    public static class ScreenLockPinPolicy
    {
        public const int MinLength = 4;
        public const int MaxLength = 12;

        public static bool IsValidPin(string pin)
        {
            if (string.IsNullOrEmpty(pin) || pin.Length < MinLength || pin.Length > MaxLength)
                return false;

            for (int i = 0; i < pin.Length; i++)
            {
                if (pin[i] < '0' || pin[i] > '9')
                    return false;
            }
            return true;
        }
    }

    public class LockPin : IDisposable
    {
        private byte[] _pinBytes;
        private bool _disposed;

        public LockPin(string pin)
        {
            if (!ScreenLockPinPolicy.IsValidPin(pin))
                throw new ArgumentException("PIN must contain 4 to 12 digits.", nameof(pin));

            _pinBytes = Encoding.UTF8.GetBytes(pin);
        }

        public bool ComparePin(string pin)
        {
            if (_disposed || !ScreenLockPinPolicy.IsValidPin(pin))
                return false;

            byte[] candidate = Encoding.UTF8.GetBytes(pin);
            try
            {
                return candidate.Length == _pinBytes.Length &&
                       CryptographicOperations.FixedTimeEquals(candidate, _pinBytes);
            }
            finally
            {
                CryptographicOperations.ZeroMemory(candidate);
            }
        }

        public void Dispose()
        {
            if (_disposed)
                return;

            if (_pinBytes != null)
            {
                CryptographicOperations.ZeroMemory(_pinBytes);
                _pinBytes = null;
            }
            _disposed = true;
            GC.SuppressFinalize(this);
        }
    }

    public class ScreenLocker : IDisposable
    {
        private readonly LockPin _pinCode;
        private bool _disposed;

        public ScreenLocker(string pin)
        {
            _pinCode = new LockPin(pin);
        }

        public bool TryUnlock(string pin)
        {
            if (_disposed)
                return false;
            return _pinCode.ComparePin(pin);
        }

        public void Dispose()
        {
            if (_disposed)
                return;
            _pinCode.Dispose();
            _disposed = true;
        }
    }
}
