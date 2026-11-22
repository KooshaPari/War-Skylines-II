"""Integer minor-unit money helpers.

P1 rule: money is stored as integer minor units, 100 per displayed credit.
No floats anywhere in the accounting path.
"""

MINOR_PER_CREDIT = 100
BASIS_POINTS = 10_000


def to_minor(credits: int) -> int:
    """Convert whole credits to minor units."""
    return credits * MINOR_PER_CREDIT


def format_credits(minor: int) -> str:
    """Render minor units as a credit string, e.g. 1234 -> '12.34'."""
    sign = "-" if minor < 0 else ""
    whole, part = divmod(abs(minor), MINOR_PER_CREDIT)
    return f"{sign}{whole}.{part:02d}"


def apply_bp(amount_minor: int, bp: int) -> int:
    """Apply a basis-point factor with a single integer floor at the boundary."""
    return (amount_minor * bp) // BASIS_POINTS


def ceil_bp(amount_minor: int, bp: int) -> int:
    """Apply a basis-point factor, rounding up."""
    return -((-amount_minor * bp) // BASIS_POINTS)


def work_points_for_power(power_service_bp: int, full_power_work_per_tick: int = 100) -> int:
    """P1 production rule: floor(full_power_work * power_service / 10000)."""
    return (full_power_work_per_tick * power_service_bp) // BASIS_POINTS
