// Copyright (c) Toni Solarin-Sodara
// Licensed under the MIT license. See LICENSE file in the project root for full license information.

namespace Coverlet.Core.Samples.Tests
{
  /// <summary>
  /// String switches whose arms each have their own target. In Debug the last comparison is a
  /// `brtrue` followed by an unconditional jump to the default arm, the same shape as the last
  /// alternative of a pattern-matching `or`, but it is a real decision.
  /// </summary>
  public static class StringEqualitySwitch
  {
    public static int SwitchExpression(string text) => text switch
    {
      "a" => 2,
      _ => 3
    };

    public static int SwitchStatement(string text)
    {
      switch (text)
      {
        case "a":
          return 2;
        default:
          return 3;
      }
    }

    public static int SwitchExpressionWithTwoConstants(string text) => text switch
    {
      "a" => 1,
      "b" => 2,
      _ => 3
    };

    public static bool NullOrConstant(string text) => text is null or "a";

    public static int SwitchArmWithOr(string text) => text switch
    {
      "a" or "b" => 1,
      _ => 3
    };

    // Six constants stay a comparison chain. The last comparison is the decision
    // between the last arm and the default arm.
    public static int SwitchExpressionWithSixConstants(string text) => text switch
    {
      "OFF" => 0,
      "FATAL" => 1,
      "ERROR" => 2,
      "WARN" => 3,
      "INFO" => 4,
      "DEBUG" => 5,
      _ => -1
    };

    // Seven constants are lowered to hash, length or character dispatch, then a
    // confirmation comparison whose failure is not a source-level branch.
    public static int SwitchExpressionWithSevenConstants(string text) => text switch
    {
      "OFF" => 0,
      "FATAL" => 1,
      "ERROR" => 2,
      "WARN" => 3,
      "INFO" => 4,
      "DEBUG" => 5,
      "TRACE" => 6,
      _ => -1
    };

    public static int SwitchStatementWithSevenConstants(string text)
    {
      switch (text)
      {
        case "OFF":
          return 0;
        case "FATAL":
          return 1;
        case "ERROR":
          return 2;
        case "WARN":
          return 3;
        case "INFO":
          return 4;
        case "DEBUG":
          return 5;
        case "TRACE":
          return 6;
        default:
          return -1;
      }
    }
  }
}
