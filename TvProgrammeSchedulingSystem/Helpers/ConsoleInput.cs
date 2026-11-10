namespace TvProgrammeSchedulingSystem.Helpers;

public static class ConsoleInput
{
    public static string ReadText(string prompt)
    {
        Console.Write(prompt);
        string? input = Console.ReadLine();

        if (input == null)
        {
            return string.Empty;
        }

        return input.Trim();
    }

    public static string? ReadOptionalText(string prompt)
    {
        string text = ReadText(prompt + " (Enter to skip): ");

        if (text.Length == 0)
        {
            return null;
        }

        return text;
    }

    public static int ReadInteger(string prompt)
    {
        while (true)
        {
            Console.Write(prompt);

            if (int.TryParse(Console.ReadLine(), out int value))
            {
                return value;
            }

            Console.WriteLine("Enter a valid whole number.");
        }
    }

    public static int? ReadOptionalInteger(string prompt)
    {
        while (true)
        {
            string text = ReadText(prompt + " (Enter to skip): ");

            if (text.Length == 0)
            {
                return null;
            }

            if (int.TryParse(text, out int value))
            {
                return value;
            }

            Console.WriteLine("Enter a valid whole number.");
        }
    }

    public static DateTime ReadDate(string prompt)
    {
        while (true)
        {
            Console.Write(prompt + " (yyyy-MM-dd or yyyy-MM-dd HH:mm): ");

            if (DateTime.TryParse(Console.ReadLine(), out DateTime value))
            {
                return value;
            }

            Console.WriteLine("Enter a valid date.");
        }
    }

    public static DateTime? ReadOptionalDate(string prompt)
    {
        while (true)
        {
            string text = ReadText(prompt + " (yyyy-MM-dd, Enter to skip): ");

            if (text.Length == 0)
            {
                return null;
            }

            if (DateTime.TryParse(text, out DateTime value))
            {
                return value;
            }

            Console.WriteLine("Enter a valid date.");
        }
    }

    public static bool ReadYesNo(string prompt)
    {
        while (true)
        {
            string text = ReadText(prompt + " (Y/N): ");

            if (text.Equals("Y", StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }

            if (text.Equals("N", StringComparison.OrdinalIgnoreCase))
            {
                return false;
            }

            Console.WriteLine("Enter Y or N.");
        }
    }

    public static string ReadPassword(string prompt)
    {
        Console.Write(prompt);
        var password = new System.Text.StringBuilder();

        while (true)
        {
            ConsoleKeyInfo key = Console.ReadKey(intercept: true);

            if (key.Key == ConsoleKey.Enter)
            {
                Console.WriteLine();
                break;
            }

            if (key.Key == ConsoleKey.Backspace)
            {
                if (password.Length > 0)
                {
                    password.Length--;
                    Console.Write("\b \b");
                }

                continue;
            }

            if (!char.IsControl(key.KeyChar))
            {
                password.Append(key.KeyChar);
                Console.Write('*');
            }
        }

        return password.ToString();
    }

    public static TimeSpan ReadTime(string prompt)
    {
        while (true)
        {
            Console.Write(prompt + " (HH:mm): ");

            if (TimeSpan.TryParse(Console.ReadLine(), out TimeSpan value))
            {
                if (value >= TimeSpan.Zero && value < TimeSpan.FromHours(24))
                {
                    return value;
                }
            }

            Console.WriteLine("Enter a valid time, for example 20:30.");
        }
    }
}