// SPDX-License-Identifier: GPL-3.0-only
// Copyright (C) 2026 reprinted

using Noxel.Core.Infrastructure;
using Xunit;

namespace Noxel.Tests;

public class MotionTimingTests
{
    [Fact]
    public void First_section_starts_with_the_page()
    {
        Assert.Equal(0, MotionTiming.SectionDelayMs(0));
        Assert.Equal(0, MotionTiming.SectionDelayMs(-1));
    }

    [Fact]
    public void Sections_follow_one_after_another()
    {
        Assert.True(MotionTiming.SectionDelayMs(1) > MotionTiming.SectionDelayMs(0));
        Assert.True(MotionTiming.SectionDelayMs(2) > MotionTiming.SectionDelayMs(1));
    }

    [Theory]
    [InlineData(3)]
    [InlineData(MotionTiming.MaxStaggeredSections)]
    [InlineData(int.MaxValue)]
    public void Whole_entrance_stays_within_budget(int index) =>
        Assert.True(MotionTiming.SectionDelayMs(index) + MotionTiming.SectionMs <= MotionTiming.EntranceBudgetMs);
}
