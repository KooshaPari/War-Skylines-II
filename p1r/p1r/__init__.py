"""P1-R: offline semantic prototype for the Civitas / War Skylines II enhancement lane.

This package implements the P1 contract from ``CSII_Prototype_V2`` outside the
game, so behaviour can be proven with executable tests before any host binding.
"""

from .commands import Result
from .engine import P1Engine
from .inventory import Lot, Store
from .ledger import Ledger, Posting
from .profile import Profile

__all__ = ["Profile", "P1Engine", "Ledger", "Posting", "Store", "Lot", "Result"]
__version__ = "0.1.0"
