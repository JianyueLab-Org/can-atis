// <copyright file="NumberFormatExtensions.cs" company="Justin Shannon">
// Copyright (c) Justin Shannon. All rights reserved.
// Licensed under the GPLv3 license. See LICENSE file in the project root for full license information.
// </copyright>

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

namespace CanAtis.Atis.Extensions;

/// <summary>
/// Provides extension methods for numeric values to convert them into various textual and formatted representations.
/// </summary>
public static class NumberFormatExtensions
{
    /// <summary>
    /// Converts a numeric value to a formatted string representation, either in group format or serial format.
    /// </summary>
    /// <param name="value">The value to format. Must implement <see cref="IConvertible"/>.</param>
    /// <param name="speakInGroupFormat">
    /// If <c>true</c>, formats the value using the group format (e.g., digit-by-digit with spacing).
    /// If <c>false</c>, uses the serial format.
    /// </param>
    /// <param name="speakLeadingZero">
    /// Optional. If <c>true</c>, includes a leading zero when using the serial format.
    /// This parameter is ignored when <paramref name="speakInGroupFormat"/> is <c>true</c>.
    /// </param>
    /// <returns>A formatted string representation of the value.</returns>
    public static string ToFormat(this IConvertible value, bool speakInGroupFormat,
        bool speakLeadingZero = false)
    {
        return speakInGroupFormat ? ToGroupForm(value) : ToSerialFormat(value, speakLeadingZero);
    }

    /// <summary>
    /// Converts the value into a group form.
    /// </summary>
    /// <param name="value">The number to convert.</param>
    /// <returns>The value in group form. For example, 10,500 would yield "ten thousand five hundred".</returns>
    public static string ToGroupForm(this IConvertible value)
    {
        var number = Convert.ToInt32(value);

        switch (number)
        {
            case 0:
                return "zero";
            case < 0:
                return "minus " + Math.Abs(number).ToGroupForm();
        }

        var words = string.Empty;

        if (number / 1000000 > 0)
        {
            words += (number / 1000000).ToGroupForm() + " million ";
            number %= 1000000;
        }

        if (number / 1000 > 0)
        {
            words += (number / 1000).ToGroupForm() + " thousand ";
            number %= 1000;
        }

        if (number / 100 > 0)
        {
            words += (number / 100).ToGroupForm() + " hundred ";
            number %= 100;
        }

        if (number > 0)
        {
            if (words != string.Empty)
            {
                words += "and ";
            }

            var unitsMap = new[]
            {
                "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven",
                "twelve", "thirteen", "fourteen", "fifteen", "sixteen", "seventeen", "eighteen", "nineteen",
            };
            var tensMap = new[]
            {
                "zero", "ten", "twenty", "thirty", "forty", "fifty", "sixty", "seventy", "eighty", "ninety",
            };

            if (number < 20)
            {
                words += unitsMap[number];
            }
            else
            {
                words += tensMap[number / 10];
                if (number % 10 > 0)
                {
                    words += "-" + unitsMap[number % 10];
                }
            }
        }

        return words;
    }

    /// <summary>
    /// Converts the value into a word string.
    /// </summary>
    /// <param name="value">The number to convert.</param>
    /// <returns>The value in word string format. For example, 10,500 would yield "one zero thousand five hundred".</returns>
    public static string ToWordString(this IConvertible value)
    {
        var number = Convert.ToInt32(value);

        var isNegative = number < 0;

        number = Math.Abs(number);

        if (number == 0)
        {
            return "zero";
        }

        if (isNegative)
        {
            return "minus " + number.ToWordString();
        }

        var words = string.Empty;

        if (number / 1000000 > 0)
        {
            words += (number / 1000000).ToWordString() + " million ";
            number %= 1000000;
        }

        if (number / 1000 > 0)
        {
            words += (number / 1000).ToWordString() + " thousand ";
            number %= 1000;
        }

        if (number / 100 > 0)
        {
            words += (number / 100).ToWordString() + " hundred ";
            number %= 100;
        }

        if (number > 0)
        {
            var unitsMap = new[]
            {
                "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "niner", "one zero", "one one",
                "one two", "one three", "one four", "one five", "one six", "one seven", "one eight", "one niner",
            };
            var tensMap = new[]
            {
                "zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "niner",
            };

            if (number < 20)
            {
                words += unitsMap[number];
            }
            else
            {
                words += tensMap[number / 10];
                if (number % 10 >= 0)
                {
                    words += " " + unitsMap[number % 10];
                }
            }
        }

        return words.TrimEnd(' ');
    }

    /// <summary>
    /// Formats a number into serial format.
    /// </summary>
    /// <param name="number">The number to format.</param>
    /// <param name="useDecimalTerminology">Whether to use "decimal" vs "point" terminology.</param>
    /// <returns>Returns the number formatted in serial format. For example, 1530 would yield "one five three zero".</returns>
    public static string? ToSerialFormat(this string? number, bool useDecimalTerminology = false)
    {
        if (string.IsNullOrEmpty(number) || !Regex.IsMatch(number, @"^[+-]?[0-9]+(\.[0-9]+)?$"))
        {
            return number;
        }

        var group = new List<string>();
        var isNegative = number.StartsWith('-');
        var isPositive = number.StartsWith('+');
        var normalizedNumber = isNegative || isPositive ? number[1..] : number;

        foreach (var numberPart in normalizedNumber.Split('.'))
        {
            var temp = new List<string>();
            foreach (var digit in numberPart.Select(ch => new string(ch, 1)))
            {
                temp.Add(int.Parse(digit).ToWordString());
            }

            group.Add(string.Join(" ", temp).Trim());
        }

        var result = string.Join(useDecimalTerminology ? " decimal " : " point ", group);
        return isNegative ? "minus " + result : isPositive ? "plus " + result : result;
    }

    /// <summary>
    /// Converts a number into serial format.
    /// </summary>
    /// <param name="value">The number to format.</param>
    /// <param name="leadingZero">Whether to prefix number with leading zero if less than 10.</param>
    /// <returns>Returns the number in serial format.</returns>
    public static string ToSerialFormat(this IConvertible value, bool leadingZero = false)
    {
        var number = Convert.ToInt32(value);

        List<string> temp = [];

        if (number < 10 && leadingZero)
        {
            temp.Add("zero");
        }

        foreach (var x in Math.Abs(number).ToString().Select(q => new string(q, 1)).ToArray())
        {
            temp.Add(int.Parse(x).ToWordString());
        }

        return $"{(number < 0 ? "minus " : string.Empty)}{string.Join(" ", temp)}";
    }

    /// <summary>
    /// Converts a number into Chinese aviation serial format (MH/T 4014: 洞幺两三四五六拐八九).
    /// </summary>
    /// <param name="number">The numeric string to format.</param>
    /// <returns>The Chinese aviation serial representation, or the original string if not numeric.</returns>
    public static string? ToChineseSerialFormat(this string? number)
    {
        if (string.IsNullOrEmpty(number) || !Regex.IsMatch(number, @"^[+-]?[0-9]+(\.[0-9]+)?$"))
        {
            return number;
        }

        var isNegative = number.StartsWith('-');
        var isPositive = number.StartsWith('+');
        var normalized = isNegative || isPositive ? number[1..] : number;

        var parts = normalized.Split('.');
        var formattedParts = parts.Select(part => string.Concat(part.Select(ChineseDigit)));
        var result = string.Join("点", formattedParts);
        return isNegative ? "负" + result : isPositive ? "正" + result : result;
    }

    /// <summary>
    /// Converts an integer into Chinese aviation serial format (MH/T 4014).
    /// </summary>
    /// <param name="value">The number to convert.</param>
    /// <param name="leadingZero">Whether to prefix single-digit numbers with "洞".</param>
    /// <returns>The Chinese aviation serial representation.</returns>
    public static string ToChineseSerialFormat(this IConvertible value, bool leadingZero = false)
    {
        var number = Convert.ToInt32(value);
        var abs = Math.Abs(number);
        var digits = leadingZero && abs < 10 ? $"0{abs}" : abs.ToString();
        var spoken = string.Concat(digits.Select(ChineseDigit));
        return number < 0 ? "负" + spoken : spoken;
    }

    /// <summary>
    /// Converts an integer into Chinese group/cardinal form (e.g. 900 -> 九百, 1200 -> 一千二百).
    /// </summary>
    /// <param name="value">The number to convert.</param>
    /// <returns>The Chinese group form.</returns>
    public static string ToChineseGroupForm(this IConvertible value)
    {
        var number = Convert.ToInt32(value);
        if (number == 0)
            return "零";

        if (number < 0)
            return "负" + Math.Abs(number).ToChineseGroupForm();

        return FormatChineseGroup(number, isLeading: true);
    }

    private static string ChineseDigit(char ch) => ch switch
    {
        '0' => "洞",
        '1' => "幺",
        '2' => "两",
        '3' => "三",
        '4' => "四",
        '5' => "五",
        '6' => "六",
        '7' => "拐",
        '8' => "八",
        '9' => "九",
        _ => ch.ToString(),
    };

    private static string FormatChineseGroup(int number, bool isLeading)
    {
        ReadOnlySpan<char> digits = "零一二三四五六七八九";

        if (number >= 10000)
        {
            var wan = number / 10000;
            var rem = number % 10000;
            var prefix = FormatChineseGroup(wan, isLeading: true) + "万";
            if (rem == 0)
                return prefix;

            var zero = rem < 1000 ? "零" : string.Empty;
            return prefix + zero + FormatChineseGroup(rem, isLeading: false);
        }

        var result = string.Empty;
        var needZero = false;

        if (number >= 1000)
        {
            var qian = number / 1000;
            result += (qian == 2 && isLeading ? "两" : digits[qian].ToString()) + "千";
            number %= 1000;
            if (number > 0 && number < 100)
                needZero = true;
        }

        if (number >= 100)
        {
            var bai = number / 100;
            var baiDigit = bai == 2 && result.Length == 0 && isLeading ? "两" : digits[bai].ToString();
            result += baiDigit + "百";
            number %= 100;
            if (number > 0 && number < 10)
                needZero = true;
        }

        if (number >= 10)
        {
            if (needZero)
            {
                result += "零";
                needZero = false;
            }

            var shi = number / 10;
            if (shi == 1 && result.Length == 0 && isLeading)
                result += "十";
            else
                result += digits[shi] + "十";

            number %= 10;
        }

        if (number > 0)
        {
            if (needZero)
                result += "零";

            result += digits[number];
        }

        return result;
    }

    /// <summary>
    /// Applies magnetic variation to a heading.
    /// </summary>
    /// <param name="value">The heading to apply magnetic variation to.</param>
    /// <param name="enabled">Whether magnetic variation is enabled.</param>
    /// <param name="magVar">The magnetic variation to apply.</param>
    /// <returns>The heading with magnetic variation applied.</returns>
    public static int ApplyMagVar(this IConvertible value, bool enabled, int? magVar = null)
    {
        var degrees = Convert.ToInt32(value);

        if (!enabled)
        {
            return degrees;
        }

        if (magVar == null)
        {
            return degrees;
        }

        if (degrees == 0)
        {
            return degrees;
        }

        if (magVar > 0)
        {
            degrees += magVar.Value;
        }
        else
        {
            degrees -= Math.Abs(magVar.Value);
        }

        return degrees.NormalizeHeading();
    }

    /// <summary>
    /// Converts a decimal frequency to a formatted string.
    /// </summary>
    /// <param name="value">The frequency to format.</param>
    /// <returns>The formatted frequency string.</returns>
    public static int ToFsdFrequencyFormat(this decimal value)
    {
        return (int)((value - 100m) * 1000m);
    }

    private static int NormalizeHeading(this IConvertible value)
    {
        var heading = Convert.ToInt32(value);

        switch (heading)
        {
            case <= 0:
                heading += 360;
                break;
            case > 360:
                heading -= 360;
                break;
        }

        return heading;
    }
}
