#!/usr/bin/env python3
"""Hello World Sudoku solver."""

from __future__ import annotations

import argparse
from pathlib import Path

Grid = list[list[int]]

EXAMPLE_PUZZLE: Grid = [
    [5, 3, 0, 0, 7, 0, 0, 0, 0],
    [6, 0, 0, 1, 9, 5, 0, 0, 0],
    [0, 9, 8, 0, 0, 0, 0, 6, 0],
    [8, 0, 0, 0, 6, 0, 0, 0, 3],
    [4, 0, 0, 8, 0, 3, 0, 0, 1],
    [7, 0, 0, 0, 2, 0, 0, 0, 6],
    [0, 6, 0, 0, 0, 0, 2, 8, 0],
    [0, 0, 0, 4, 1, 9, 0, 0, 5],
    [0, 0, 0, 0, 8, 0, 0, 7, 9],
]


def parse_puzzle(text: str) -> Grid:
    rows = [line.strip() for line in text.splitlines() if line.strip()]
    if len(rows) != 9 or any(len(row) != 9 for row in rows):
        raise ValueError("Sudoku puzzles must contain 9 rows of 9 characters")

    try:
        grid = [[0 if char in ".0" else int(char) for char in row] for row in rows]
    except ValueError as error:
        raise ValueError("Puzzle cells must be digits 1-9, 0, or .") from error

    if any(value < 0 or value > 9 for row in grid for value in row):
        raise ValueError("Puzzle cells must be digits 1-9, 0, or .")
    return grid


def is_valid(grid: Grid, row: int, column: int, value: int) -> bool:
    if value in grid[row]:
        return False
    if any(grid[index][column] == value for index in range(9)):
        return False

    box_row = row // 3 * 3
    box_column = column // 3 * 3
    return all(
        grid[index][other] != value
        for index in range(box_row, box_row + 3)
        for other in range(box_column, box_column + 3)
    )


def solve(grid: Grid) -> bool:
    for row in range(9):
        for column in range(9):
            if grid[row][column] != 0:
                continue
            for value in range(1, 10):
                if is_valid(grid, row, column, value):
                    grid[row][column] = value
                    if solve(grid):
                        return True
                    grid[row][column] = 0
            return False
    return True


def format_grid(grid: Grid) -> str:
    lines = []
    for row_number, row in enumerate(grid):
        if row_number in (3, 6):
            lines.append("------+-------+------")
        lines.append(" ".join(str(value) for value in row[0:3]) + " | "
                     + " ".join(str(value) for value in row[3:6]) + " | "
                     + " ".join(str(value) for value in row[6:9]))
    return "\n".join(lines)


def main() -> int:
    parser = argparse.ArgumentParser(description="Print Hello World and solve a Sudoku puzzle")
    parser.add_argument("puzzle", type=Path, nargs="?", help="file containing 9 Sudoku rows")
    arguments = parser.parse_args()

    print("Hello, World! Sudoku time.")
    puzzle = EXAMPLE_PUZZLE if arguments.puzzle is None else parse_puzzle(arguments.puzzle.read_text())
    print("\nPuzzle:")
    print(format_grid(puzzle))

    if not solve(puzzle):
        print("\nNo solution found.")
        return 1

    print("\nSolution:")
    print(format_grid(puzzle))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
