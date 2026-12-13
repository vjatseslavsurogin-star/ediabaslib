#if BAVARIAN_USB_BASELINE
using System.Text.RegularExpressions;
namespace BmwDeepObd
{
    internal static class BavarianPrivacy
    {
        private static readonly Regex Vin=new Regex(@"(?i)(?<![A-Z0-9])[A-HJ-NPR-Z0-9]{17}(?![A-Z0-9])",RegexOptions.CultureInvariant);
        private static readonly Regex Mac=new Regex(@"(?i)(?<![0-9A-F])(?:[0-9A-F]{2}[:-]){5}[0-9A-F]{2}(?![0-9A-F])",RegexOptions.CultureInvariant);
        private static readonly Regex Secret=new Regex(@"(?im)^(\s*(?:AndroidSigningStorePass|AndroidSigningKeyPass|password|passphrase|api[_ -]?key|access[_ -]?token)\s*[:=]\s*).*$",RegexOptions.CultureInvariant);
        internal static string Redact(string value)
        {
            string safe=Secret.Replace(value??"","$1[redacted]");
            return Mac.Replace(Vin.Replace(safe,"[VIN redacted]"),"[MAC redacted]");
        }
    }
}
#endif
